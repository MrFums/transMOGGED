using System;
using System.Collections.Generic;
using EFT.InventoryLogic;
using UnityEngine;

namespace Transmogged
{
    // SPT 5.0's game is IL2CPP, 4.1's is plain .NET. What's asked of the game differently is in Interop.Spt5.cs and
    // Interop.Spt41.cs, under the same names, so the rest of the code is written once.
    internal static partial class Interop
    {
        // the item and everything in it
        public static IEnumerable<Item> AllItems(Item root) => root == null ? Array.Empty<Item>() : Items(root.GetAllItems());

        // the item and everything mounted on it, but nothing from its pockets or grids
        public static List<Item> SlotItems(Item root)
        {
            var items = new List<Item>();
            if (root != null)
                Mounted(root, items, 0);
            return items;
        }

        private static void Mounted(Item item, List<Item> into, int depth)
        {
            into.Add(item);
            Slots slots = depth < 32 ? item.TryCast<CompoundItem>()?.Slots : null;
            if (slots == null)
                return;
            foreach (Slot slot in slots)
            {
                Item inside = slot?.ContainedItem;
                if (inside != null)
                    Mounted(inside, into, depth + 1);
            }
        }

        public static RectTransform Rect(GameObject go) => go == null ? null : go.transform.TryCast<RectTransform>();

        public static RectTransform Rect(Component component) => component == null ? null : component.transform.TryCast<RectTransform>();

        // for our own pictures: the game unloads what nothing in a scene uses
        public static T Keep<T>(this T made) where T : UnityEngine.Object
        {
            made.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return made;
        }
    }
}
