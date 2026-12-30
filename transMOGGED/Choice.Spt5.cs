using System.Collections.Generic;
using System.Linq;
using EFT.InventoryLogic;

namespace Transmogged
{
    // what a look is on
    internal enum Scope
    {
        Item,
        Slot,
        Magazines
    }

    // what's picked in the look picker, before Apply. Both menu styles use it.
    internal sealed class Choice
    {
        public readonly Item Item;
        // the choice next to "this item"; null when there's only the item, like a loose gun part
        public readonly Scope? Wider;
        public Scope On;
        // the picked look, null for the item's own
        public string Look;
        public bool ShowAll = !Plugin.DiscoveredOnly.Value;

        private readonly string _shown;
        private readonly Dictionary<string, bool> _discovered = new Dictionary<string, bool>();

        public Choice(Item item)
        {
            Item = item;
            if (Menu.IsMain(item))
                Wider = Rules.KindOf(item) == Kind.Magazine ? Scope.Magazines : Kept.CanKeep(item) ? Scope.Slot : (Scope?)null;

            Looks.TryGet(item, out _shown);
            Look = _shown;
            // this item, unless it already has the look of its slot or of all magazines
            Scope? now = Looks.ScopeOf(item);
            On = now == null || Wider == null ? Scope.Item : now.Value;
        }

        // the one it already shows is known, whatever your character has examined
        public bool Discovered(ItemTemplate look)
        {
            string id = Rules.IdOf(look);
            if (!_discovered.TryGetValue(id, out bool discovered))
                _discovered[id] = discovered = id == _shown || Rules.Discovered(look);
            return discovered;
        }

        // discovered ones first, both by name
        public List<ItemTemplate> Candidates() => Rules.Candidates(Item).OrderBy(look => Discovered(look) ? 0 : 1).ToList();

        // can be picked, and shows its picture and name
        public bool Open(ItemTemplate look) => ShowAll || Discovered(look);

        // back to what it shows now, when the picked look can't be picked any more
        public void Recheck()
        {
            ItemTemplate look = Rules.Template(Look);
            if (look != null && !Open(look))
                Look = _shown;
        }

        public string WiderLabel => Wider == Scope.Magazines ? "ALL MAGAZINES" : "THIS SLOT";

        public bool Changed => Look != _shown || Look != Looks.Picked(Item, On);

        // undiscovered looks are offered as silhouettes, with a Show all button
        public static readonly bool Covers = true;

        // what hiding it does, in words
        public string Hiding => Where;

        // what the pick goes on, in words
        public string Where
        {
            get
            {
                if (Wider == null)
                    return "";
                switch (On)
                {
                    case Scope.Magazines:
                        return "On every magazine it fits.";
                    case Scope.Slot:
                        return Rules.IsGear(Rules.KindOf(Item)) ? "On whatever you wear in this slot." : "In this slot on every gun of this kind.";
                    default:
                        return "Only on this item.";
                }
            }
        }

        public void Apply() => Looks.Apply(Item, Look, On);
    }
}
