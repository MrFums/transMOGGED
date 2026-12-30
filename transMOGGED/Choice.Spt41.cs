using System.Collections.Generic;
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

    // What's picked in the look picker, before Apply. On SPT 4.1 "Looks follow" and "One look for all magazines" in F12
    // say what a look goes on, so there's nothing to choose here. The same calls as Choice.Spt5.cs.
    internal sealed class Choice
    {
        public readonly Item Item;
        public readonly Scope? Wider = null;
        public Scope On = Scope.Item;
        // the picked look, null for the item's own
        public string Look;
        public bool ShowAll = true;

        private readonly string _shown;

        public Choice(Item item)
        {
            Item = item;
            Looks.TryGet(item, out _shown);
            Look = _shown;
        }

        // no silhouettes: "Examined items only" in F12 leaves the others out
        public static readonly bool Covers = false;

        public bool Discovered(ItemTemplate look) => true;

        public List<ItemTemplate> Candidates() => Rules.Candidates(Item);

        public bool Open(ItemTemplate look) => true;

        public void Recheck()
        {
        }

        public string WiderLabel => "";

        public bool Changed => Look != _shown;

        // what hiding it does, in words
        public string Hiding => "Stats, weight and everything else stay the real item's.";

        // what else the pick changes, in words
        public string Where => Plugin.OneMagazine.Value && Rules.KindOf(Item) == Kind.Magazine ? "On every magazine it fits." : "";

        public void Apply() => Looks.Apply(Item, Look);
    }
}
