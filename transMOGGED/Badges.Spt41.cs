using EFT.InventoryLogic;
using EFT.UI.DragAndDrop;
using UnityEngine;
using UnityEngine.UI;

namespace Transmogged
{
    // SPT 4.1: a small violet tag in the corner of the item.
    internal static partial class Badges
    {
        private const float PlaceInterval = 0.5f;
        private const float CompactWidth = 100f;

        // the whole tag counts, right away
        public const float Rim = float.MaxValue;
        public const float Dwell = 0f;

        private static float _nextPlace;

        // the tag looks the same wherever the look comes from
        public static bool FromSlot(Item item) => false;

        private static void Added(ItemView view)
        {
        }

        private static void Upkeep()
        {
            if (Time.realtimeSinceStartup < _nextPlace)
                return;
            _nextPlace = Time.realtimeSinceStartup + PlaceInterval;
            foreach (ItemView view in Alive(Marked))
            {
                if (view.isActiveAndEnabled)
                    Place(view);
            }
        }

        private static void Place(ItemView view)
        {
            float x = 3f;
            if (view is GridItemView grid && grid._bindPanel != null && grid._bindPanel.gameObject.activeInHierarchy
                && grid._bindPanel.transform is RectTransform bind)
                x += bind.rect.width + 2f;

            Transform badge = view.transform.Find(BadgeName);
            if (badge == null)
                return;
            bool compact = ((RectTransform)view.transform).rect.width < CompactWidth;
            foreach (Transform part in badge)
                part.gameObject.SetActive(part.name == "Corner" == compact);
            ((RectTransform)badge).anchoredPosition = compact ? new Vector2(x - 2f, -1f) : new Vector2(x, -2f);
            badge.SetAsLastSibling();

        }

        private static void SetTag(ItemView view, Item item, bool show)
        {
            Transform tag = view.transform.Find(BadgeName);
            if (tag == null && show)
                tag = CreateTag(view);
            if (tag != null)
                tag.gameObject.SetActive(show);
            if (show)
                Place(view);
        }

        private static Transform CreateTag(ItemView view)
        {
            var go = Interop.NewObject(BadgeName);
            var rect = Interop.Rect(go);
            rect.SetParent(view.transform, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.sizeDelta = new Vector2(18f, 16f);

            Image glow = Child(rect, "Glow", Art.Glow, Art.Violet, new Vector2(-8f, -8f), new Vector2(8f, 8f));
            Child(rect, "Hex", Art.Hex, Color.white, Vector2.zero, Vector2.zero).preserveAspect = true;
            Sprite arrows = Art.Arrows;
            if (arrows != null)
                Child(rect, "Arrows", arrows, Color.white, new Vector2(4f, 3.5f), new Vector2(-4f, -3.5f)).preserveAspect = true;
            Image corner = Child(rect, "Corner", Art.Corner, Art.Violet, Vector2.zero, Vector2.zero);
            corner.rectTransform.anchorMin = corner.rectTransform.anchorMax = corner.rectTransform.pivot = new Vector2(0f, 1f);
            corner.rectTransform.sizeDelta = new Vector2(11f, 11f);
            rect.gameObject.AddComponent<Breathe>().Glow = glow;
            return rect;
        }

        private static Image Child(RectTransform parent, string name, Sprite sprite, Color color, Vector2 offsetMin, Vector2 offsetMax)
        {
            var go = Interop.NewObject(name);
            var rect = Interop.Rect(go);
            rect.SetParent(parent, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = offsetMin;
            rect.offsetMax = offsetMax;
            var image = go.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }
    }

    internal class Breathe : MonoBehaviour
    {
        public Image Glow;
        private float _offset;

        private void Awake() => _offset = UnityEngine.Random.value * 6f;

        private void Update()
        {
            if (Glow == null)
                return;
            float t = (Mathf.Sin((Time.unscaledTime + _offset) * 2.2f) + 1f) * 0.5f;
            Color c = Glow.color;
            c.a = Mathf.Lerp(0.18f, 0.6f, t);
            Glow.color = c;
        }
    }
}
