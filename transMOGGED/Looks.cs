using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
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

        // Hot path, called from Item.Prefab. In order: what another player picked for an item they carry, the item's own
        // look, a look for all magazines, the look of the slot it's in.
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
            string id = item.Id;
            if (_own.TryGetValue(id, out templateId) || Linked.TryGetValue(id, out templateId))
            {
                if (templateId != item.StringTemplateId)
                    return true;
                // kept plain, whatever its slot looks like
                templateId = null;
                return false;
            }
            if (!Kept.Any || owner == null || owner != Menu.MyId)
                return false;
            if (Kept.ForMagazine(item, out templateId))
                return templateId != null;
            return Kept.ForSlot(item, out templateId);
        }

        // where the look an item shows comes from, null when it shows its own
        public static Scope? ScopeOf(Item item)
        {
            if (item == null)
                return null;
            if (_own.TryGetValue(item.Id, out string own))
                return Kept.InSlot(item) && Kept.Rule(item) == own ? Scope.Slot : Scope.Item;
            if (!TryGet(item, out string shown))
                return null;
            if (OwnerOf(item) != Menu.MyId || Linked.ContainsKey(item.Id))
                return Scope.Item;
            if (Kept.ForMagazine(item, out string magazine) && magazine == shown)
                return Scope.Magazines;
            return Kept.ForSlot(item, out string slot) && slot == shown ? Scope.Slot : Scope.Item;
        }

        // the look picked for just this item, for its slot, or for all magazines
        public static string Picked(Item item, Scope scope)
        {
            string look;
            switch (scope)
            {
                case Scope.Slot:
                    return Kept.Rule(item);
                case Scope.Magazines:
                    return Kept.ForMagazine(item, out look) ? look : null;
                default:
                    return _own.TryGetValue(item.Id, out look) && look != item.StringTemplateId ? look : null;
            }
        }

        // before a raid starts, the gear in a profile may not say whose it is yet
        public static bool TryGetFor(string profileId, Item item, out string templateId)
        {
            if (profileId != null && Remote.TryGetValue(profileId, out Dictionary<string, string> theirs))
                return theirs.TryGetValue(item.Id, out templateId);
            return Mine(item, profileId, out templateId) || TryRemote(item.Id, out templateId);
        }

        private static string OwnerOf(Item item) => item.Owner?.TryCast<ItemController>()?.ID;

        // another person's gear. Bots count as yours: an AI teammate (PIT FireTeam) wears gear you gave it, and other bots'
        // item ids are new, so they never match a look of yours.
        private static bool IsOtherPlayer(string profileId)
        {
            if (profileId == Menu.MyId || !Singleton<GameWorld>.Instantiated)
                return false;
            var players = Singleton<GameWorld>.Instance?.AllAlivePlayersList;
            if (players == null)
                return false;
            for (int i = 0; i < players.Count; i++)
            {
                Player player = players[i];
                if (player != null && player.ProfileId == profileId)
                    return !player.IsYourPlayer && !player.IsAI;
            }
            return false;
        }

        public static bool IsHidden(Item item) => TryGet(item, out string id) && id == Hidden && Rules.IsGear(Rules.KindOf(item));

        // null goes back to the item's own look
        public static void Apply(Item item, string templateId, Scope scope)
        {
            if (item == null)
                return;
            string plain = item.StringTemplateId;
            if (string.IsNullOrEmpty(templateId) || templateId == plain)
                templateId = null;

            var touched = new List<string>();
            _own.Remove(item.Id);
            switch (scope)
            {
                case Scope.Slot:
                    Kept.PickSlot(item, templateId);
                    break;
                case Scope.Magazines:
                    foreach (Item magazine in Menu.Magazines())
                    {
                        if (magazine.StringTemplateId != plain && !Rules.Fits(item, magazine.Template))
                            continue;
                        _own.Remove(magazine.Id);
                        touched.Add(magazine.Id);
                    }
                    Kept.PickMagazine(item, templateId);
                    break;
                default:
                    if (templateId != null)
                        _own[item.Id] = templateId;
                    else if (Mine(item, OwnerOf(item), out _))
                        _own[item.Id] = plain;
                    break;
            }
            Recount();
            Save();

            // the same slot on another gun of this kind, and other magazines, change with it
            touched.Add(item.Id);
            Refresh(touched);
        }

        private static void Refresh(IEnumerable<string> ids)
        {
            var touched = new HashSet<string>(ids);
            foreach (Item each in Il2Cpp.AllItems(Menu.Equipment))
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
            foreach (Item item in Il2Cpp.AllItems(equipment))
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
            if ((_count == 0 && !Kept.Any) || original == null || copy == null || Il2Cpp.Same(original, copy))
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
            foreach (Item item in Il2Cpp.AllItems(copy))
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
                else if (_own.TryGetValue(original.Id, out string own) && own == original.StringTemplateId)
                    Linked[id] = own;
                else
                    Linked.Remove(id);
            }

            Il2CppReferenceArray<Slot> from = original.TryCast<CompoundItem>()?.Slots, to = copy.TryCast<CompoundItem>()?.Slots;
            if (from == null || to == null)
                return;
            foreach (Slot slot in from)
            {
                Item inside = slot?.ContainedItem;
                if (inside == null)
                    continue;
                string slotId = slot.ID;
                Item other = to.FirstOrDefault(s => s.ID == slotId)?.ContainedItem;
                if (other != null)
                    LinkTree(inside, other);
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
        private const string MagazinesKey = "magazines";
        private const string VersionKey = "version";
        private const string Version = "2";

        private static readonly string FilePath = Store.PathOf("transMOGGED.kept.json");

        // slot -> look, plus the looks for all magazines, last picked first
        private static Dictionary<string, string> _rules = new Dictionary<string, string>();
        private static List<string> _magazines = new List<string>();

        public static bool Any => _rules.Count > 0 || _magazines.Count > 0;

        public static void Load(bool slotLooksWereOff)
        {
            _rules = Store.Read(FilePath, "kept looks");
            if (_rules.Remove(MagazinesKey, out string magazines))
                _magazines = magazines.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList();
            if (_rules.Remove(VersionKey) || !Any)
                return;
            // turned off, 1.1.1 left the old ones in the file
            if (slotLooksWereOff)
                _rules.Clear();
            Save();
        }

        private static void Save()
        {
            var all = new Dictionary<string, string>(_rules) { [VersionKey] = Version };
            if (_magazines.Count > 0)
                all[MagazinesKey] = string.Join(",", _magazines);
            Store.Write(FilePath, all, "kept looks");
        }

        // looks that anything you pick up in a raid could get
        public static IEnumerable<string> Templates()
        {
            var looks = new HashSet<string>(_magazines);
            looks.UnionWith(_rules.Where(r => r.Key.StartsWith("gear/", StringComparison.Ordinal)).Select(r => r.Value));
            return looks;
        }

        // gear/<slots> for what you wear, <gun>/<slots> for parts on a gun
        // For loose gear, wouldBe gives the slot it's worn in.
        private static string KeyFor(Item item, bool wouldBe = false)
        {
            string path = "";
            string key = null;
            Item node = item;
            for (int depth = 0; depth < 32; depth++)
            {
                Slot slot = node?.CurrentAddress?.Container?.TryCast<Slot>();
                Item parent = slot?.ParentItem;
                if (parent == null || Il2Cpp.Same(parent, node))
                    return key ?? (wouldBe && WornIn(node) is string worn ? "gear/" + worn + path : null);
                path = "/" + slot.ID + path;
                if (Il2Cpp.Is<Weapon>(parent))
                    key = parent.StringTemplateId + path;
                else if (Il2Cpp.Is<InventoryEquipment>(parent))
                    return key ?? "gear" + path;
                node = parent;
            }
            return key;
        }

        private static string WornIn(Item item)
        {
            switch (Rules.KindOf(item?.Template))
            {
                case Kind.Headwear: return nameof(EquipmentSlot.Headwear);
                case Kind.FaceCover: return nameof(EquipmentSlot.FaceCover);
                case Kind.Eyewear: return nameof(EquipmentSlot.Eyewear);
                case Kind.Headset: return nameof(EquipmentSlot.Earpiece);
                case Kind.BodyArmor: return nameof(EquipmentSlot.ArmorVest);
                case Kind.Rig: return nameof(EquipmentSlot.TacticalVest);
                case Kind.Backpack: return nameof(EquipmentSlot.Backpack);
                case Kind.Armband: return nameof(EquipmentSlot.ArmBand);
                default: return null;
            }
        }

        public static bool InSlot(Item item) => KeyFor(item) != null;

        // in a slot, or gear that has one to go in
        public static bool CanKeep(Item item) => KeyFor(item, true) != null;

        public static string Rule(Item item)
        {
            string key = _rules.Count > 0 ? KeyFor(item, true) : null;
            return key != null && _rules.TryGetValue(key, out string look) ? look : null;
        }

        public static bool ForSlot(Item item, out string templateId)
        {
            templateId = null;
            if (_rules.Count == 0 || Rules.KindOf(item) == Kind.None)
                return false;
            string key = KeyFor(item);
            return key != null && _rules.TryGetValue(key, out templateId) && Rules.Shows(item, templateId);
        }

        // true when a look for all magazines decides this one: null then is a magazine that is that look already
        public static bool ForMagazine(Item item, out string templateId)
        {
            templateId = null;
            if (_magazines.Count == 0 || Rules.KindOf(item) != Kind.Magazine)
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

        public static void PickSlot(Item item, string templateId)
        {
            string key = KeyFor(item, true);
            if (key == null)
                return;
            if (templateId == null)
                _rules.Remove(key);
            else
                _rules[key] = templateId;
            Save();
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
        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions { WriteIndented = true };

        public static string PathOf(string file) => Path.Combine(Path.GetDirectoryName(typeof(Plugin).Assembly.Location), file);

        public static Dictionary<string, string> Read(string path, string what)
        {
            try
            {
                if (File.Exists(path))
                    return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? new Dictionary<string, string>();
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
                File.WriteAllText(temp, JsonSerializer.Serialize(data, Options));
                File.Move(temp, path, true);
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Couldn't save {what} to {path}: {e.Message}");
            }
        }
    }
}
