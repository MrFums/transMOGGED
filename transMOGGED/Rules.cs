using System;
using System.Collections.Generic;
using System.Linq;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;

namespace Transmogged
{
    public enum Kind
    {
        None,
        Stock,
        PistolGrip,
        Foregrip,
        Handguard,
        Receiver,
        GasBlock,
        ChargingHandle,
        Muzzle,
        Suppressor,
        Barrel,
        Mount,
        RailCover,
        Magazine,
        IronSight,
        Headwear,
        Rig,
        Backpack,
        BodyArmor,
        FaceCover,
        Eyewear,
        Headset,
        Armband,
        Belt,
        // NVGs, thermals, their mounts, ear pieces and face shields on a helmet
        HelmetPart
    }

    internal static class Rules
    {
        // WTT Pack n Strap's belts are vests underneath, under this parent node
        private const string BeltParent = "6815465859b8c6ff13f94026";

        // What's needed from a template, read from the game once. They stay loaded as long as the game runs, and keeping
        // the template here keeps its address from being used for anything else.
        private sealed class Facts
        {
            public ItemTemplate Template;
            public string Id;
            public string Path;
            public Kind Kind;
            public int Family;
            // itself and the item classes above it
            public HashSet<string> Nodes;
        }

        private sealed class Allows
        {
            public ItemFilter Filter;
            public HashSet<string> In;
            public HashSet<string> Out;
        }

        private static readonly Dictionary<Ref, Facts> Known = new Dictionary<Ref, Facts>();
        private static readonly Dictionary<Ref, Allows> Filters = new Dictionary<Ref, Allows>();
        private static readonly Dictionary<string, ItemTemplate> ById = new Dictionary<string, ItemTemplate>();
        private static readonly Dictionary<Kind, List<ItemTemplate>> ByKind = new Dictionary<Kind, List<ItemTemplate>>();
        private static readonly HashSet<string> Empty = new HashSet<string>();

        public static bool IsGear(Kind kind) => kind >= Kind.Headwear;

        public static string Label(Kind kind)
        {
            switch (kind)
            {
                case Kind.PistolGrip: return "pistol grip";
                case Kind.GasBlock: return "gas block";
                case Kind.ChargingHandle: return "charging handle";
                case Kind.RailCover: return "rail cover";
                case Kind.BodyArmor: return "body armor";
                case Kind.FaceCover: return "face cover";
                case Kind.HelmetPart: return "helmet part";
                default: return kind.ToString().ToLowerInvariant();
            }
        }

        private static Facts Of(ItemTemplate t)
        {
            if (Known.TryGetValue(Interop.Ptr(t), out Facts facts))
                return facts;

            var nodes = new HashSet<string>();
            int depth = 0;
            for (ItemTemplate node = t; node != null && depth < 32; node = node.Parent, depth++)
                nodes.Add(node.StringId);
            facts = new Facts
            {
                Template = t,
                Id = t.StringId,
                Path = t.Prefab?.path,
                Kind = t.Parent?.StringId == BeltParent ? Kind.Belt : Sort(t),
                Family = Interop.Is<NightVisionTemplate>(t) || Interop.Is<ThermalVisionTemplate>(t) ? 1 : Interop.Is<MountTemplate>(t) ? 2 : 0,
                Nodes = nodes
            };
            Known[Interop.Ptr(t)] = facts;
            return facts;
        }

        private static Kind Sort(ItemTemplate t)
        {
            if (Interop.Is<ModTemplate>(t))
            {
                if (Interop.Is<SilencerTemplate>(t)) return Kind.Suppressor;
                if (Interop.Is<MuzzleModTemplate>(t)) return Kind.Muzzle;
                if (Interop.Is<StockTemplate>(t)) return Kind.Stock;
                if (Interop.Is<PistolGripTemplate>(t)) return Kind.PistolGrip;
                if (Interop.Is<ForegripTemplate>(t)) return Kind.Foregrip;
                if (Interop.Is<HandguardTemplate>(t)) return Kind.Handguard;
                if (Interop.Is<ReceiverTemplate>(t)) return Kind.Receiver;
                if (Interop.Is<GasblockTemplate>(t)) return Kind.GasBlock;
                if (Interop.Is<ChargeTemplate>(t)) return Kind.ChargingHandle;
                if (Interop.Is<BarrelTemplate>(t)) return Kind.Barrel;
                if (Interop.Is<MountTemplate>(t)) return Kind.Mount;
                if (Interop.Is<RailCoversTemplate>(t)) return Kind.RailCover;
                if (Interop.Is<IronSightTemplate>(t)) return Kind.IronSight;
                if (Interop.Is<CylinderMagazineTemplate>(t)) return Kind.None;
                if (Interop.Is<MagazineTemplate>(t)) return Kind.Magazine;
                if (Interop.Is<NightVisionTemplate>(t) || Interop.Is<ThermalVisionTemplate>(t)) return Kind.HelmetPart;
                return Kind.None;
            }
            if (Interop.Is<SearchableItemTemplate>(t))
            {
                if (Interop.Is<VestTemplate>(t)) return Kind.Rig;
                if (Interop.Is<BackpackTemplate>(t)) return Kind.Backpack;
                return Kind.None;
            }
            if (!Interop.Is<EquipmentTemplate>(t))
                return Kind.None;
            if (Interop.Is<HeadwearTemplate>(t)) return Kind.Headwear;
            if (Interop.Is<ArmorTemplate>(t)) return Kind.BodyArmor;
            if (Interop.Is<FaceCoverTemplate>(t)) return Kind.FaceCover;
            if (Interop.Is<VisorsTemplate>(t)) return Kind.Eyewear;
            if (Interop.Is<HeadphonesTemplate>(t)) return Kind.Headset;
            if (Interop.Is<ArmBandTemplate>(t)) return Kind.Armband;
            if (Interop.Is<ArmorPlateTemplate>(t)) return Kind.None;
            // what's left of armored equipment: ear pieces and face shields that go on helmets
            return Interop.Is<ArmoredEquipmentTemplate>(t) ? Kind.HelmetPart : Kind.None;
        }

        // the same for the same text every time the game runs, which C#'s own isn't: the game keeps some pictures on disk
        public static int Hash(string text)
        {
            unchecked
            {
                int hash = (int)2166136261;
                foreach (char c in text)
                    hash = (hash ^ c) * 16777619;
                return hash;
            }
        }

        public static string IdOf(ItemTemplate t) => Of(t).Id;

        public static string PathOf(ItemTemplate t) => t == null ? null : Of(t).Path;

        public static Kind KindOf(ItemTemplate t) => t == null ? Kind.None : Of(t).Kind;

        // a mount is a helmet part on a helmet and a gun part anywhere else; a night vision or thermal device on a gun
        // is a scope, and those keep their real look
        public static Kind KindOf(Item item)
        {
            ItemTemplate template = item?.Template;
            if (template == null)
                return Kind.None;
            Facts facts = Of(template);
            if (facts.Kind == Kind.Mount && Host(item) is Item host && IsGear(KindOf(host.Template)))
                return Kind.HelmetPart;
            if (facts.Kind == Kind.HelmetPart && facts.Family == 1 && Interop.Is<Weapon>(Host(item)))
                return Kind.None;
            return facts.Kind;
        }

        // the first item above this one that isn't a mod: the gun or the helmet it sits on. Null when there is none,
        // like a loose mount lying in a raid, whose address points back at itself.
        private static Item Host(Item item)
        {
            Item current = item;
            for (int depth = 0; depth < 32; depth++)
            {
                Item parent = current.CurrentAddress?.Container?.ParentItem;
                if (parent == null || Interop.Same(parent, current))
                    return null;
                if (!Interop.Is<Mod>(parent))
                    return parent;
                current = parent;
            }
            return null;
        }

        // the kinds a look can have for an item of this kind
        private static bool LooksLike(Kind itemKind, ItemTemplate look)
        {
            Kind kind = KindOf(look);
            return kind == itemKind || (itemKind == Kind.HelmetPart && kind == Kind.Mount);
        }

        public static bool CanTransmog(Item item)
        {
            Kind kind = KindOf(item);
            return kind != Kind.None && Plugin.KindEnabled(kind);
        }

        public static ItemTemplate Template(string id)
        {
            if (string.IsNullOrEmpty(id) || id == Looks.Hidden || !Singleton<ItemFactory>.Instantiated)
                return null;
            Index();
            return ById.TryGetValue(id, out ItemTemplate t) ? t : null;
        }

        private static Ref _indexed;
        private static int _indexedCount;

        // The game's own table is keyed by a struct, which isn't safe to look things up by from here. It's made again
        // when the game loads its items again.
        private static void Index()
        {
            JsonType.ItemTemplates templates = Singleton<ItemFactory>.Instance.ItemTemplates;
            if (templates == null)
                return;
            int count = templates.Count;
            if (Interop.Ptr(templates).Equals(_indexed) && count == _indexedCount)
                return;

            ById.Clear();
            ByKind.Clear();
            foreach (ItemTemplate t in templates.Values)
            {
                string id = t?.StringId;
                if (!string.IsNullOrEmpty(id))
                    ById[id] = t;
            }
            _indexed = Interop.Ptr(templates);
            _indexedCount = count;
        }

        public static bool HasModel(ItemTemplate t) => t != null && !string.IsNullOrEmpty(Of(t).Path);

        public static bool Fits(Item item, ItemTemplate look)
        {
            ItemTemplate own = item?.Template;
            if (own == null || !HasModel(look) || Interop.Same(look, own) || Of(look).Id == Of(own).Id)
                return false;
            Kind kind = KindOf(item);
            if (kind == Kind.None || !LooksLike(kind, look) || !Plugin.KindEnabled(kind))
                return false;
            if (kind == Kind.HelmetPart && Of(look).Family != Of(own).Family)
                return false;

            if (kind == Kind.Magazine && !SameMagazine(own, look))
                return false;

            ItemFilters filters = item.CurrentAddress?.Container?.TryCast<Slot>()?.Filters;
            if (filters != null && filters.Length > 0 && !Allowed(filters, look))
                return false;

            // mods attach to the bone named after their slot, so on a gun every filled slot has to exist on the look.
            // Gear borrows the bone from its real model when the look has none (see Bones).
            if (!IsGear(kind))
            {
                Slots lookSlots = null;
                foreach (Slot slot in FilledSlots(item))
                {
                    lookSlots ??= look.TryCast<CompoundItemTemplate>()?.Slots;
                    if (Named(lookSlots, slot.ID) == null)
                        return false;
                }
            }
            return true;
        }

        private static Slot Named(Slots slots, string id)
        {
            if (slots == null)
                return null;
            foreach (Slot slot in slots)
            {
                if (string.Equals(slot.ID, id, StringComparison.OrdinalIgnoreCase))
                    return slot;
            }
            return null;
        }

        // slots with a mod in them that the game attaches to a bone; armor plates don't need one
        public static List<Slot> FilledSlots(Item item)
        {
            var filled = new List<Slot>();
            Slots slots = item?.TryCast<CompoundItem>()?.Slots;
            if (slots == null)
                return filled;
            foreach (Slot slot in slots)
            {
                Item mod = slot?.ContainedItem;
                if (mod != null && !Interop.Is<ArmorSlot>(slot) && !Interop.Is<ArmorPlate>(mod))
                    filled.Add(slot);
            }
            return filled;
        }

        public static bool HasMods(Item item) => FilledSlots(item).Count > 0;

        // whether the look has a slot of this name that takes this mod, so the look's bone for it is made for the mod.
        // Slot names are shared between helmets for different things: the FAST's ear piece slot is the Exfil's face
        // shield slot.
        public static bool LookTakes(ItemTemplate look, string slotId, Item mod)
        {
            Slot own = Named(look?.TryCast<CompoundItemTemplate>()?.Slots, slotId);
            if (own == null || mod?.Template == null)
                return false;
            ItemFilters filters = own.Filters;
            return filters == null || filters.Length == 0 || Allowed(filters, mod.Template);
        }

        public static bool Shows(Item item, string templateId) =>
            templateId == Looks.Hidden ? IsGear(KindOf(item)) : Fits(item, Template(templateId));

        private static bool SameMagazine(ItemTemplate own, ItemTemplate other)
        {
            MagazineTemplate real = own.TryCast<MagazineTemplate>(), look = other.TryCast<MagazineTemplate>();
            if (real == null || look == null || real.ReloadMagType != look.ReloadMagType)
                return false;
            StackSlot rounds = First(real.Cartridges), lookRounds = First(look.Cartridges);
            if (rounds == null || lookRounds == null || rounds.MaxCount != lookRounds.MaxCount)
                return false;
            return Rounds(rounds).Overlaps(Rounds(lookRounds));
        }

        private static StackSlot First(StackSlots slots) => slots == null || slots.Length == 0 ? null : slots[0];

        private static HashSet<string> Rounds(StackSlot slot)
        {
            ItemFilters filters = slot.Filters;
            if (filters == null || filters.Length == 0)
                return Empty;
            if (filters.Length == 1)
                return Of(filters[0]).In;
            var all = new HashSet<string>();
            foreach (ItemFilter filter in filters)
                all.UnionWith(Of(filter).In);
            return all;
        }

        private static Allows Of(ItemFilter filter)
        {
            if (Filters.TryGetValue(Interop.Ptr(filter), out Allows allows))
                return allows;
            allows = new Allows { Filter = filter, In = Ids(filter.Filter), Out = Ids(filter.ExcludedFilter) };
            Filters[Interop.Ptr(filter)] = allows;
            return allows;
        }

        private static HashSet<string> Ids(MongoIds ids)
        {
            if (ids == null || ids.Length == 0)
                return Empty;
            var set = new HashSet<string>();
            foreach (MongoID id in ids)
                set.Add(id.ToString());
            return set;
        }

        private static bool Allowed(ItemFilters filters, ItemTemplate t)
        {
            HashSet<string> nodes = Of(t).Nodes;
            foreach (ItemFilter filter in filters)
            {
                if (filter == null)
                    continue;
                Allows allows = Of(filter);
                if (allows.In.Overlaps(nodes) && !allows.Out.Overlaps(nodes))
                    return true;
            }
            return false;
        }

        // every look the item can take. On SPT 5.0 also the undiscovered ones, the picker covers those.
        public static List<ItemTemplate> Candidates(Item item)
        {
            Kind kind = KindOf(item);
            if (kind == Kind.None)
                return new List<ItemTemplate>();

            string own = PathOf(item.Template) ?? "";
#if SPT5
            // of items that look the same, one you've discovered stands for all
            var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var fitting = All(kind).Where(t => Fits(item, t) && !string.Equals(PathOf(t), own, StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (ItemTemplate t in fitting)
            {
                if (Discovered(t))
                    known.Add(PathOf(t));
            }
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return fitting
                .Where(t => (!known.Contains(PathOf(t)) || Discovered(t)) && seen.Add(PathOf(t)))
                .ToList();
#else
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { own };
            return All(kind)
                .Where(t => Fits(item, t) && (!Plugin.ExaminedOnly.Value || Discovered(t)) && seen.Add(PathOf(t)))
                .ToList();
#endif
        }

        public static bool Discovered(ItemTemplate t) =>
#if SPT5
            t.ExaminedByDefault || Menu.Session?.Profile?.Encyclopedia?.Examined(t) == true;
#else
            t.ExaminedByDefault || Menu.Session?.Profile?.Encyclopedia?.ContainsKey(t._id) == true;
#endif

        private static List<ItemTemplate> All(Kind kind)
        {
            Index();
            if (ByKind.TryGetValue(kind, out List<ItemTemplate> list))
                return list;

            list = ById.Values
                .Where(t => LooksLike(kind, t) && HasModel(t) && !t.QuestItem)
                .Select(t => new KeyValuePair<string, ItemTemplate>(Name(t), t))
                .Where(t => !string.IsNullOrWhiteSpace(t.Key))
                .OrderBy(t => t.Key, StringComparer.CurrentCultureIgnoreCase)
                .Select(t => t.Value)
                .ToList();
            ByKind[kind] = list;
            return list;
        }

        public static string Name(ItemTemplate t)
        {
            if (t == null)
                return "";
            string name = t.NameLocalizationKey.Localized();
            return name == t.NameLocalizationKey ? t.Name : name;
        }

        public static string ShortName(ItemTemplate t)
        {
            if (t == null)
                return "";
            string name = t.ShortNameLocalizationKey.Localized();
            return name == t.ShortNameLocalizationKey ? t.ShortName : name;
        }
    }
}
