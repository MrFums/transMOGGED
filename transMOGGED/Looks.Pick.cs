using System;
using System.Collections.Generic;
using System.Linq;
using EFT.InventoryLogic;

namespace Transmogged
{
    // You pick what a look goes on (see Choice). An item's own look goes before one for all magazines, and that
    // before the look of the slot it's in.
    internal static partial class Looks
    {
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

        // up to 1.2.0 on SPT 4.1 a look for all magazines went before a magazine's own look, so the old ones under it go
        public static void DropCovered(IEnumerable<Item> magazines)
        {
            var touched = new List<string>();
            foreach (Item magazine in magazines)
            {
                if (_own.ContainsKey(magazine.Id) && Kept.ForMagazine(magazine, out _) && _own.Remove(magazine.Id))
                    touched.Add(magazine.Id);
            }
            if (touched.Count == 0)
                return;
            Recount();
            Save();
            Refresh(touched);
        }
    }

    internal static partial class Kept
    {
        private const string Version = "2";
        // read from an older file, but the magazines haven't been looked at yet: that takes your profile
        private const string HalfWay = "1";
        // SPT 4.1 up to 1.2.0: which item gave a slot its look
        private const string FromKey = "from";

        private static bool _oldMagazines;

        // the two settings are from older versions, where they were in F12
        public static void Load(bool slotLooksWereOff, bool oneMagazineWasOff)
        {
            _rules = Store.Read(FilePath, "kept looks");
            if (_rules.Remove(MagazinesKey, out string magazines))
                _magazines = magazines.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            _rules.Remove(FromKey);
            if (_rules.Remove(VersionKey, out string version))
            {
                _oldMagazines = version == HalfWay;
                return;
            }
            if (!Any)
                return;
            // turned off, the old ones were left in the file
            if (slotLooksWereOff)
                _rules.Clear();
            if (oneMagazineWasOff)
                _magazines.Clear();
            _oldMagazines = _magazines.Count > 0;
            Save();
        }

        public static void Tick()
        {
            if (!_oldMagazines || Menu.MyId == null || Menu.InRaid)
                return;
            _oldMagazines = false;
            Looks.DropCovered(Menu.Magazines());
            Save();
        }

        private static void Save()
        {
            var all = new Dictionary<string, string>(_rules) { [VersionKey] = _oldMagazines ? HalfWay : Version };
            if (_magazines.Count > 0)
                all[MagazinesKey] = string.Join(",", _magazines);
            Store.Write(FilePath, all, "kept looks");
        }

        public static bool InSlot(Item item) => KeyFor(item) != null;

        // in a slot, or gear that has one to go in
        public static bool CanKeep(Item item) => KeyFor(item, true) != null;

        public static string Rule(Item item)
        {
            string key = _rules.Count > 0 ? KeyFor(item, true) : null;
            return key != null && _rules.TryGetValue(key, out string look) ? look : null;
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
}
