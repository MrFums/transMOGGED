using System;
using System.Collections.Generic;
using EFT.InventoryLogic;
using EFT.UI.DragAndDrop;
using UnityEngine;
using UnityEngine.UI;

namespace Transmogged
{
    // An outline when the look is on the item, corners when it comes from its slot or is on all magazines.
    internal static partial class Badges
    {
        // how far in from an item's edge counts as on its mark, and how long the mouse has to stay there
        public const float Rim = 9f;
        public const float Dwell = 0.25f;

        // The game makes the new view while the item is still on its way to its new place, so a new view is looked at
        // again for a while after.
        private sealed class Fresh
        {
            public ItemView View;
            public Ref Container;
            public Ref Owner;
            public float Next;
            public float Wait;
        }

        private const float FirstLook = 0.1f;
        private const float LastWait = 6f;
        private const int LooksPerFrame = 40;

        private static readonly Dictionary<Ref, Fresh> Settling = new Dictionary<Ref, Fresh>();

        private static void Added(ItemView view)
        {
            var fresh = new Fresh { View = view, Wait = FirstLook, Next = Time.realtimeSinceStartup + FirstLook };
            Where(view, out fresh.Container, out fresh.Owner);
            Settling[Interop.Ptr(view)] = fresh;
        }

        private static void Where(ItemView view, out Ref container, out Ref owner)
        {
            Item item = view.Item;
            var inside = item?.CurrentAddress?.Container;
            var owned = item?.Owner;
            container = inside == null ? default : Interop.Ptr(inside);
            owner = owned == null ? default : Interop.Ptr(owned);
        }

        private static void Upkeep()
        {
            if (Settling.Count == 0)
                return;
            float now = Time.realtimeSinceStartup;
            int left = LooksPerFrame;
            List<Ref> done = null;
            foreach (KeyValuePair<Ref, Fresh> pair in Settling)
            {
                Fresh fresh = pair.Value;
                if (now < fresh.Next)
                    continue;
                if (left-- <= 0)
                    break;
                if (fresh.View != null)
                {
                    Where(fresh.View, out Ref container, out Ref owner);
                    if (container != fresh.Container || owner != fresh.Owner)
                    {
                        fresh.Container = container;
                        fresh.Owner = owner;
                        bool before = Marked.ContainsKey(pair.Key);
                        Guarded(fresh.View, false);
                        if (Icons.ShowLooks && before != Marked.ContainsKey(pair.Key))
                            fresh.View.RefreshIcon();
                    }
                }
                fresh.Wait *= 2f;
                fresh.Next = now + fresh.Wait;
                if (fresh.View == null || fresh.Wait > LastWait)
                    (done ??= new List<Ref>()).Add(pair.Key);
            }
            if (done == null)
                return;
            foreach (Ref key in done)
                Settling.Remove(key);
        }

        // the look of the slot or of all magazines, not of this item. For a gun: when that goes for all its parts.
        public static bool FromSlot(Item item)
        {
            if (Looks.IsHidden(item))
                return Looks.ScopeOf(item) == Scope.Slot;
            List<KeyValuePair<Item, ItemTemplate>> looked = Looked(item);
            foreach (KeyValuePair<Item, ItemTemplate> pair in looked)
            {
                if (Looks.ScopeOf(pair.Key) == Scope.Item)
                    return false;
            }
            return looked.Count > 0;
        }

        private static void SetTag(ItemView view, Item item, bool show)
        {
            Transform tag = view.transform.Find(BadgeName);
            if (!show)
            {
                if (tag != null)
                    tag.gameObject.SetActive(false);
                return;
            }
            if (tag == null)
                tag = CreateTag(view);
            tag.GetComponent<Image>().sprite = FromSlot(item) ? Art.Corners : Art.Outline;
            tag.gameObject.SetActive(true);
            tag.SetAsLastSibling();
        }

        private static Transform CreateTag(ItemView view)
        {
            var go = Interop.NewObject(BadgeName);
            var rect = Interop.Rect(go);
            rect.SetParent(view.transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            go.AddComponent<LayoutElement>().ignoreLayout = true;
            var image = go.AddComponent<Image>();
            image.type = Image.Type.Sliced;
            image.fillCenter = false;
            image.color = Art.Violet;
            image.raycastTarget = false;
            return rect;
        }
    }
}
