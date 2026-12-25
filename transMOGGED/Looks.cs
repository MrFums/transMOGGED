using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using Newtonsoft.Json;
using UnityEngine;

namespace Transmogged
{
    internal static class Looks
    {
        public const string Hidden = "hidden";

        private const int MaxLinked = 4000;

        private static readonly string FilePath = Store.PathOf("transMOGGED.looks.json");

        private static Dictionary<string, string> _own = new Dictionary<string, string>();

        private static readonly Dictionary<string, Dictionary<string, string>> Remote = new Dictionary<string, Dictionary<string, string>>();

        private static readonly Dictionary<string, string> Linked = new Dictionary<string, string>();

        private static int _count;

        public static event Action<IEnumerable<string>> Changed;

        public static int OwnCount => _own.Count;

        public static IEnumerable<string> OwnTemplates() => _own.Values.Distinct().ToList();

        public static void Load()
        {
            _own = Store.Read(FilePath, "looks");
            Recount();
        }

        private static void Save() => Store.Write(FilePath, _own, "looks");

        private static void Recount()
        {
            _count = _own.Count + Linked.Count + Remote.Values.Sum(r => r.Count);
        }

        // Hot path, called from Item.Prefab. In order: what another player picked for an item they carry, a look for all
        // magazines, the item's own look, the look of the slot it's in.
        public static bool TryGet(Item item, out string templateId)
        {
            templateId = null;
            if (item == null || (_count == 0 && !Kept.Any))
                return false;

            string owner = OwnerOf(item);
            if (owner != null && Remote.TryGetValue(owner, out Dictionary<string, string> theirs))
                return Plugin.ShowOthers.Value && theirs.TryGetValue(item.Id, out templateId);

            if (!Mine(item, owner, out templateId) && !(Plugin.ShowOthers.Value && TryRemote(item.Id, out templateId)))
                return false;
            if (owner == null || !IsOtherPlayer(owner))
                return true;
            templateId = null;
            return false;
        }

        private static bool Mine(Item item, string owner, out string templateId)
        {
            bool carried = Kept.Any && owner != null && owner == Menu.MyId;
            if (carried && Kept.ForMagazine(item, out templateId))
                return templateId != null;
            string id = item.Id;
            if (_own.TryGetValue(id, out templateId) || Linked.TryGetValue(id, out templateId))
                return true;
            return carried && Kept.ForSlot(item, out templateId);
        }

        // before a raid starts, the gear in a profile may not say whose it is yet
        public static bool TryGetFor(string profileId, Item item, out string templateId)
        {
            if (profileId != null && Remote.TryGetValue(profileId, out Dictionary<string, string> theirs))
                return theirs.TryGetValue(item.Id, out templateId);
            return Mine(item, profileId, out templateId) || TryRemote(item.Id, out templateId);
        }

        private static string OwnerOf(Item item) => (item.Owner as ItemController)?.ID;

        // another person's gear. Bots count as yours: an AI teammate (PIT FireTeam) wears gear you gave it, and other bots'
        // item ids are new, so they never match a look of yours.
        private static bool IsOtherPlayer(string profileId)
        {
            if (profileId == Menu.MyId || !Singleton<GameWorld>.Instantiated)
                return false;
            return Singleton<GameWorld>.Instance.allAlivePlayersByID.TryGetValue(profileId, out Player player)
                   && player != null && !player.IsYourPlayer && !player.IsAI;
        }

        public static bool IsHidden(Item item) => TryGet(item, out string id) && id == Hidden && Rules.IsGear(Rules.KindOf(item));

        public static bool TryGetOwn(string itemId, out string templateId) => _own.TryGetValue(itemId, out templateId);

        // null goes back to the item's own look
        public static void Apply(Item item, string templateId)
        {
            if (item == null)
                return;
            if (string.IsNullOrEmpty(templateId) || templateId == item.StringTemplateId)
                templateId = null;

            bool all = Plugin.OneMagazine.Value && Rules.KindOf(item) == Kind.Magazine;
            if (templateId == null || all)
                _own.Remove(item.Id);
            else
                _own[item.Id] = templateId;
            Recount();
            Save();

            if (all)
                Kept.PickMagazine(item, templateId);
            if (templateId == null)
                Kept.Forget(item);
            else if (!all && Plugin.Follow.Value == LooksFollow.Slot)
                Kept.Remember(item, templateId);

            // the same slot on another gun of this kind, and other magazines, change with it
            Refresh(item);
        }

        public static void Refresh(Item item = null)
        {
            var touched = new HashSet<string>();
            if (item != null)
                touched.Add(item.Id);
            foreach (Item each in Menu.Equipment?.GetAllItems() ?? Enumerable.Empty<Item>())
                touched.Add(each.Id);
            Changed?.Invoke(touched);
        }

        // what others should see on this gear
        public static Dictionary<string, string> OwnFor(Item equipment)
        {
            var result = new Dictionary<string, string>();
            if (equipment == null || (_count == 0 && !Kept.Any))
                return result;
            string me = Menu.MyId;
            foreach (Item item in equipment.GetAllItems())
            {
                if (Mine(item, OwnerOf(item) ?? me, out string templateId))
                    result[item.Id] = templateId;
            }
            return result;
        }

        public static void SetRemote(string profileId, Dictionary<string, string> looks)
        {
            if (string.IsNullOrEmpty(profileId))
                return;
            Remote.TryGetValue(profileId, out Dictionary<string, string> old);
            Remote[profileId] = looks ?? new Dictionary<string, string>();
            Recount();

            // looks are sent again when their gear changes, so only what's different is drawn again
            var touched = new HashSet<string>();
            foreach (KeyValuePair<string, string> look in Remote[profileId])
            {
                if (old == null || !old.TryGetValue(look.Key, out string before) || before != look.Value)
                    touched.Add(look.Key);
            }
            if (old != null)
                touched.UnionWith(old.Keys.Where(id => !Remote[profileId].ContainsKey(id)));
            if (touched.Count > 0)
                Changed?.Invoke(touched);
        }

        public static void ClearRemote()
        {
            if (Remote.Count == 0)
                return;
            Remote.Clear();
            Recount();
        }

        public static void Link(Item original, Item copy)
        {
            if ((_count == 0 && !Kept.Any) || original == null || copy == null || ReferenceEquals(original, copy))
                return;
            if (Linked.Count > MaxLinked)
                Linked.Clear();

            LinkTree(original, copy);
            Recount();
        }

        public static void Unlink(Item copy)
        {
            if (copy == null || Linked.Count == 0)
                return;
            foreach (Item item in copy.GetAllItems())
                Linked.Remove(item.Id);
            Recount();
        }

        private static void LinkTree(Item original, Item copy)
        {
            string id = copy.Id;
            if (original.Id != id)
            {
                // a copy made again keeps no look from before
                if (TryGet(original, out string templateId) && Rules.Shows(original, templateId))
                    Linked[id] = templateId;
                else
                    Linked.Remove(id);
            }

            if (!(original is CompoundItem from) || !(copy is CompoundItem to))
                return;
            foreach (Slot slot in from.Slots)
            {
                if (slot.ContainedItem == null)
                    continue;
                Slot other = to.Slots.FirstOrDefault(s => s.ID == slot.ID);
                if (other?.ContainedItem != null)
                    LinkTree(slot.ContainedItem, other.ContainedItem);
            }
        }

        private static bool TryRemote(string itemId, out string templateId)
        {
            foreach (Dictionary<string, string> looks in Remote.Values)
            {
                if (looks.TryGetValue(itemId, out templateId))
                    return true;
            }
            templateId = null;
            return false;
        }
    }

    // Looks tied to a slot, and looks for all magazines. They're worked out from where an item is, so whatever is put in
    // the slot shows the slot's look for as long as it's there, in a raid too, and nothing is saved on the item.
    internal static class Kept
    {
        private const float Interval = 1f;
        private const string MagazinesKey = "magazines";

        private static readonly string FilePath = Store.PathOf("transMOGGED.kept.json");

        // slot -> look, plus the looks for all magazines, last picked first
        private static Dictionary<string, string> _rules = new Dictionary<string, string>();
        private static List<string> _magazines = new List<string>();
        private static float _next;

        public static bool Any => (_rules.Count > 0 && Plugin.Follow.Value == LooksFollow.Slot)
                                  || (_magazines.Count > 0 && Plugin.OneMagazine.Value);

        public static void Load()
        {
            _rules = Store.Read(FilePath, "kept looks");
            if (!_rules.TryGetValue(MagazinesKey, out string magazines))
                return;
            _rules.Remove(MagazinesKey);
            _magazines = magazines.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();
        }

        private static void Save()
        {
            var all = new Dictionary<string, string>(_rules);
            if (_magazines.Count > 0)
                all[MagazinesKey] = string.Join(",", _magazines);
            Store.Write(FilePath, all, "kept looks");
        }

        // looks that anything you pick up in a raid could get
        public static IEnumerable<string> Templates()
        {
            var looks = new HashSet<string>();
            if (Plugin.Follow.Value == LooksFollow.Slot)
                looks.UnionWith(_rules.Where(r => r.Key.StartsWith("gear/", StringComparison.Ordinal)).Select(r => r.Value));
            if (Plugin.OneMagazine.Value)
                looks.UnionWith(_magazines);
            return looks;
        }

        // gear/<slots> for what you wear, <gun>/<slots> for parts on a gun
        private static string KeyFor(Item item)
        {
            string path = "";
            string key = null;
            for (Item node = item; node?.CurrentAddress?.Container is Slot slot; node = slot.ParentItem)
            {
                path = "/" + slot.ID + path;
                if (slot.ParentItem is Weapon weapon)
                    key = weapon.StringTemplateId + path;
                else if (slot.ParentItem is InventoryEquipment)
                    return key ?? "gear" + path;
            }
            return key;
        }

        public static bool ForSlot(Item item, out string templateId)
        {
            templateId = null;
            if (_rules.Count == 0 || Plugin.Follow.Value != LooksFollow.Slot || Rules.KindOf(item) == Kind.None)
                return false;
            string key = KeyFor(item);
            return key != null && _rules.TryGetValue(key, out templateId) && Rules.Shows(item, templateId);
        }

        // true when a look for all magazines decides this one: null then is a magazine that is that look already
        public static bool ForMagazine(Item item, out string templateId)
        {
            templateId = null;
            if (_magazines.Count == 0 || !Plugin.OneMagazine.Value || Rules.KindOf(item) != Kind.Magazine)
                return false;
            string own = item.StringTemplateId;
            foreach (string look in _magazines)
            {
                if (look == own)
                    return true;
                if (!Rules.Fits(item, Rules.Template(look)))
                    continue;
                templateId = look;
                return true;
            }
            return false;
        }

        public static void PickMagazine(Item item, string templateId)
        {
            if (templateId == null)
            {
                string own = item.StringTemplateId;
                _magazines.RemoveAll(look => look == own || Rules.Fits(item, Rules.Template(look)));
            }
            else
            {
                _magazines.Remove(templateId);
                _magazines.Insert(0, templateId);
            }
            Save();
        }

        public static void Remember(Item item, string templateId)
        {
            string key = KeyFor(item);
            if (key == null || (_rules.TryGetValue(key, out string current) && current == templateId))
                return;
            _rules[key] = templateId;
            Save();
        }

        public static void Forget(Item item)
        {
            string key = KeyFor(item);
            if (key != null && _rules.Remove(key))
                Save();
        }

        // an item that has its own look gives it to the slot you put it in
        public static void Tick()
        {
            if (Time.realtimeSinceStartup < _next)
                return;
            _next = Time.realtimeSinceStartup + Interval;
            if (Plugin.Follow.Value != LooksFollow.Slot || Looks.OwnCount == 0 || Menu.InRaid)
                return;

            Item equipment = Menu.Session?.Profile?.Inventory?.Equipment;
            if (equipment == null)
                return;
            foreach (Item item in equipment.GetAllItems((IContainer container) => container is Slot).ToList())
            {
                if (Looks.TryGetOwn(item.Id, out string own) && Rules.CanTransmog(item) && Rules.Shows(item, own))
                    Remember(item, own);
            }
        }
    }

    // Other players get your looks when they join the raid, and again when they change: something you loot can take the
    // look of the slot you put it in.
    internal static class Sharing
    {
        private const float Interval = 2f;

        public static Action<Dictionary<string, string>> Send;

        private static Dictionary<string, string> _sent;
        private static float _next;

        public static void Tick()
        {
            if (Send == null || Time.realtimeSinceStartup < _next)
                return;
            _next = Time.realtimeSinceStartup + Interval;
            if (!Menu.InRaid)
            {
                _sent = null;
                return;
            }
            Item equipment = Menu.Equipment;
            if (equipment == null)
                return;
            Dictionary<string, string> looks = Looks.OwnFor(equipment);
            if (_sent != null ? Same(looks, _sent) : looks.Count == 0)
                return;
            _sent = looks;
            Send(looks);
        }

        private static bool Same(Dictionary<string, string> a, Dictionary<string, string> b) =>
            a.Count == b.Count && a.All(look => b.TryGetValue(look.Key, out string other) && other == look.Value);
    }

    internal static class Store
    {
        public static string PathOf(string file) => Path.Combine(Path.GetDirectoryName(typeof(Plugin).Assembly.Location), file);

        public static Dictionary<string, string> Read(string path, string what)
        {
            try
            {
                if (File.Exists(path))
                    return JsonConvert.DeserializeObject<Dictionary<string, string>>(File.ReadAllText(path)) ?? new Dictionary<string, string>();
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Couldn't read {path}, starting with no {what}: {e.Message}");
            }
            return new Dictionary<string, string>();
        }

        public static void Write(string path, Dictionary<string, string> data, string what)
        {
            try
            {
                string temp = path + ".tmp";
                File.WriteAllText(temp, JsonConvert.SerializeObject(data, Formatting.Indented));
                if (File.Exists(path))
                    File.Delete(path);
                File.Move(temp, path);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Couldn't save {what} to {path}: {e.Message}");
            }
        }
    }
}
