using System;
using System.Collections.Generic;
using System.Linq;
using EFT.InventoryLogic;
using UnityEngine;

namespace Transmogged
{
    // SPT 4.1: "Looks follow" and "One look for all magazines" in F12 say what a look goes on. A look for all magazines
    // goes before the item's own look, and that before the look of the slot it's in.
    internal static partial class Looks
    {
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

        public static bool TryGetOwn(string itemId, out string templateId) => _own.TryGetValue(itemId, out templateId);

        // null goes back to the item's own look
        public static void Apply(Item item, string templateId)
        {
            if (item == null)
                return;
            if (string.IsNullOrEmpty(templateId) || templateId == item.StringTemplateId)
                templateId = null;

            bool all = Plugin.OneMagazine.Value && Rules.KindOf(item) == Kind.Magazine;
            _own.TryGetValue(item.Id, out string before);
            if (templateId == null || all)
                _own.Remove(item.Id);
            else
                _own[item.Id] = templateId;
            Recount();
            Save();

            if (all)
                Kept.PickMagazine(item, templateId);
            if (templateId == null)
                Kept.Forget(item, before);
            else if (!all && Plugin.Follow.Value == LooksFollow.Slot)
                Kept.Remember(item, templateId);

            // the same slot on another gun of this kind, and other magazines, change with it
            Refresh(new[] { item.Id });
        }

        public static void Refresh() => Refresh(Array.Empty<string>());
    }

    internal static partial class Kept
    {
        private const float Interval = 1f;
        private const string FromKey = "from";

        // slot -> the item that gave it its look
        private static Dictionary<string, string> _from = new Dictionary<string, string>();
        private static float _next;

        private static bool SlotsOn => Plugin.Follow.Value == LooksFollow.Slot;
        private static bool MagazinesOn => Plugin.OneMagazine.Value;

        public static void Load()
        {
            _rules = Store.Read(FilePath, "kept looks");
            _rules.Remove(VersionKey);
            if (_rules.Remove(MagazinesKey, out string magazines))
                _magazines = magazines.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            if (_rules.Remove(FromKey, out string from))
                _from = from.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(f => f.Split('='))
                    .Where(f => f.Length == 2).ToDictionary(f => f[0], f => f[1]);
        }

        private static void Save()
        {
            var all = new Dictionary<string, string>(_rules);
            if (_magazines.Count > 0)
                all[MagazinesKey] = string.Join(",", _magazines);
            if (_from.Count > 0)
                all[FromKey] = string.Join(",", _from.Select(f => f.Key + "=" + f.Value));
            Store.Write(FilePath, all, "kept looks");
        }

        public static void Remember(Item item, string templateId)
        {
            string key = KeyFor(item);
            if (key == null || (_rules.TryGetValue(key, out string current) && current == templateId && _from.ContainsKey(key)))
                return;
            _rules[key] = templateId;
            _from[key] = item.Id;
            Save();
        }

        // The slot loses its look with the item. An item that isn't in a slot (in the stash) takes the look it had off the
        // slots it gave it to, and off the slot it's worn in: older files don't say which item a look came from.
        public static void Forget(Item item, string had)
        {
            var slots = new List<string>();
            string key = KeyFor(item);
            if (key != null)
                slots.Add(key);
            else if (had != null)
                slots.AddRange(_from.Where(f => f.Value == item.Id).Select(f => f.Key).Append(KeyFor(item, true))
                    .Where(k => k != null && _rules.TryGetValue(k, out string look) && look == had));

            bool changed = false;
            foreach (string slot in slots)
            {
                changed |= _rules.Remove(slot);
                _from.Remove(slot);
            }
            if (changed)
                Save();
        }

        // an item that has its own look gives it to the slot you put it in
        public static void Tick()
        {
            if (Time.realtimeSinceStartup < _next)
                return;
            _next = Time.realtimeSinceStartup + Interval;
            if (!SlotsOn || Looks.OwnCount == 0 || Menu.InRaid)
                return;

            foreach (Item item in Interop.SlotItems(Menu.Session?.Profile?.Inventory?.Equipment))
            {
                if (Looks.TryGetOwn(item.Id, out string own) && Rules.CanTransmog(item) && Rules.Shows(item, own))
                    Remember(item, own);
            }
        }
    }
}
