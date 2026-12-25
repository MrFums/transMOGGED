using System.Collections.Generic;
using System;
using BepInEx.Unity.IL2CPP.Configuration;
using EFT.InventoryLogic;
using EFT.UI.DragAndDrop;
using EFT;
using HarmonyLib;
using TMPro;
using UnityEngine.UI;
using UnityEngine;

namespace Transmogged
{
    internal static class Badges
    {
        private const string BadgeName = "transMOGGED.Badge";

        // by address: the game hands out a new wrapper for the same view every time
        private static readonly Dictionary<IntPtr, ItemView> Views = new Dictionary<IntPtr, ItemView>();
        private static readonly Dictionary<IntPtr, ItemView> Marked = new Dictionary<IntPtr, ItemView>();

        // The game makes the new view while the item is still on its way to its new place, so a new view is looked at
        // again for a while after.
        private sealed class Fresh
        {
            public ItemView View;
            public IntPtr Container;
            public IntPtr Owner;
            public float Next;
            public float Wait;
        }

        private const float FirstLook = 0.1f;
        private const float LastWait = 6f;
        private const int LooksPerFrame = 40;

        private static readonly Dictionary<IntPtr, Fresh> Settling = new Dictionary<IntPtr, Fresh>();

        public static void Apply(Harmony harmony)
        {
            var target = AccessTools.Method(typeof(ItemView), nameof(ItemView.NewItemView))
                         ?? throw new MissingMethodException(nameof(ItemView), nameof(ItemView.NewItemView));
            harmony.Patch(target, postfix: new HarmonyMethod(typeof(Badges), nameof(Postfix)));
        }

        private static void Postfix(ItemView __instance)
        {
            Views[__instance.Pointer] = __instance;
            Guarded(__instance, false);

            var fresh = new Fresh { View = __instance, Wait = FirstLook, Next = Time.realtimeSinceStartup + FirstLook };
            Where(__instance, out fresh.Container, out fresh.Owner);
            Settling[__instance.Pointer] = fresh;
        }

        private static void Where(ItemView view, out IntPtr container, out IntPtr owner)
        {
            Item item = view.Item;
            container = item?.CurrentAddress?.Container?.Pointer ?? IntPtr.Zero;
            owner = item?.Owner?.Pointer ?? IntPtr.Zero;
        }

        private static void Settle()
        {
            if (Settling.Count == 0)
                return;
            float now = Time.realtimeSinceStartup;
            int left = LooksPerFrame;
            List<IntPtr> done = null;
            foreach (KeyValuePair<IntPtr, Fresh> pair in Settling)
            {
                Fresh fresh = pair.Value;
                if (now < fresh.Next)
                    continue;
                if (left-- <= 0)
                    break;
                if (fresh.View != null)
                {
                    Where(fresh.View, out IntPtr container, out IntPtr owner);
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
                    (done ??= new List<IntPtr>()).Add(pair.Key);
            }
            if (done == null)
                return;
            foreach (IntPtr key in done)
                Settling.Remove(key);
        }

        public static void Refresh()
        {
            foreach (ItemView view in Alive(Views))
                Guarded(view, true);
        }

        private static List<ItemView> Alive(Dictionary<IntPtr, ItemView> views)
        {
            var alive = new List<ItemView>(views.Count);
            List<IntPtr> gone = null;
            foreach (KeyValuePair<IntPtr, ItemView> view in views)
            {
                if (view.Value != null)
                    alive.Add(view.Value);
                else
                    (gone ??= new List<IntPtr>()).Add(view.Key);
            }
            if (gone != null)
            {
                foreach (IntPtr key in gone)
                    views.Remove(key);
            }
            return alive;
        }

        private static void Guarded(ItemView view, bool refreshIcon)
        {
            try
            {
                Update(view, refreshIcon);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Couldn't mark an item view: {e.Message}");
            }
        }

        private static void Update(ItemView view, bool refreshIcon)
        {
            Item item = view.Item;
            bool marked = Plugin.Enabled.Value && ShowsLook(item);
            bool wasMarked = Marked.ContainsKey(view.Pointer);
            if (marked)
                Marked[view.Pointer] = view;
            else
                Marked.Remove(view.Pointer);

            SetTag(view, item, marked && Plugin.ShowBadge.Value);

            if (refreshIcon && item != null && (wasMarked || Looked(item).Count > 0))
                view.RefreshIcon();
        }

        public static void Tick()
        {
            KeyboardShortcut key = Plugin.PeekKey.Value;
            bool peeking = key.MainKey != KeyCode.None && Keys.IsPressed(key) && Menu.CanPeek;
            if (peeking != Icons.Peeking)
            {
                Icons.Peeking = peeking;
                foreach (ItemView view in Alive(Marked))
                {
                    if (view.isActiveAndEnabled)
                        Guarded(view, true);
                }
            }

            Settle();
            LookTip.Update(Marked.Values, BadgeName);
        }

        private static bool ShowsLook(Item item)
        {
            if (item == null)
                return false;
            if (Looks.IsHidden(item))
                return true;
            Item parent = item.CurrentAddress?.Container?.TryCast<Slot>()?.ParentItem;
            if (!Il2Cpp.Is<Mod>(parent) && !Il2Cpp.Is<Weapon>(parent))
                return Looked(item).Count > 0;
            return Looks.TryGet(item, out string templateId) && Rules.Fits(item, Rules.Template(templateId));
        }

        public static List<KeyValuePair<Item, ItemTemplate>> Looked(Item item)
        {
            var result = new List<KeyValuePair<Item, ItemTemplate>>();
            if (item == null)
                return result;
            foreach (Item each in Il2Cpp.SlotItems(item))
            {
                if (!Looks.TryGet(each, out string templateId))
                    continue;
                ItemTemplate look = Rules.Template(templateId);
                if (look != null && Rules.Fits(each, look))
                    result.Add(new KeyValuePair<Item, ItemTemplate>(each, look));
            }
            return result;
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
            var go = Il2Cpp.NewObject(BadgeName);
            var rect = Il2Cpp.Rect(go);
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

    internal static class LookTip
    {
        private const float Width = 196f;
        private const float Height = 132f;
        private const float Padding = 8f;
        // how far in from an item's edge counts as on its mark, and how long the mouse has to stay there
        private const float Rim = 9f;
        private const float Dwell = 0.25f;

        private static GameObject _root;
        private static RectTransform _panel;
        private static Canvas _canvas;
        private static Image _icon;
        private static TextMeshProUGUI _title;
        private static TextMeshProUGUI _name;
        private static ItemView _shown;
        private static ItemView _waiting;
        private static float _since;
        private static bool _hasMouse;
        private static Vector2 _mouse;

        public static void Update(IEnumerable<ItemView> views, string tagName)
        {
            ItemView hovered = null;
            _hasMouse = Keys.Mouse(out _mouse);
            foreach (ItemView view in views)
            {
                if (_hasMouse && view != null && view.isActiveAndEnabled && Over(view, tagName))
                {
                    hovered = view;
                    break;
                }
            }

            if (!Il2Cpp.Same(hovered, _waiting))
            {
                _waiting = hovered;
                _since = Time.unscaledTime;
            }
            if (hovered != null && !Il2Cpp.Same(hovered, _shown) && Time.unscaledTime - _since < Dwell)
                hovered = null;

            if (!Il2Cpp.Same(hovered, _shown))
            {
                _shown = hovered;
                if (hovered != null)
                    Show(hovered);
                else if (_root != null)
                    _root.SetActive(false);
            }
            if (hovered != null)
                Follow();
        }

        private static bool Over(ItemView view, string tagName)
        {
            RectTransform tag = Il2Cpp.Rect(view.transform.Find(tagName));
            if (tag == null || !tag.gameObject.activeInHierarchy)
                return false;
            Canvas canvas = tag.GetComponentInParent<Canvas>();
            if (canvas != null)
                canvas = canvas.rootCanvas;
            Camera camera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            if (!RectTransformUtility.RectangleContainsScreenPoint(tag, _mouse, camera)
                || !RectTransformUtility.ScreenPointToLocalPointInRectangle(tag, _mouse, camera, out Vector2 at))
                return false;
            Rect rect = tag.rect;
            return Math.Min(Math.Min(at.x - rect.xMin, rect.xMax - at.x), Math.Min(at.y - rect.yMin, rect.yMax - at.y)) <= Rim;
        }

        private static void Show(ItemView view)
        {
            if (_root == null)
                Build(view.GetComponentInChildren<TextMeshProUGUI>(true));

            Item item = view.Item;
            if (Looks.IsHidden(item))
            {
                _title.text = "HIDDEN";
                _name.text = Badges.FromSlot(item) ? "Nothing shows in this slot" : "Not shown on your character";
                _icon.color = Color.clear;
                _icon.sprite = null;
                IconBinder.Bind(_icon, null);
                _root.SetActive(true);
                return;
            }

            bool real = Icons.ShowLooks;
            List<KeyValuePair<Item, ItemTemplate>> looked = Badges.Looked(item);
            _title.text = real ? "REAL ITEM" : !Badges.FromSlot(item) ? "LOOKS LIKE"
                : Rules.KindOf(item) == Kind.Magazine ? "ALL MAGAZINES LOOK LIKE" : "THIS SLOT LOOKS LIKE";
            _name.text = real ? item.LocalizedName() : looked.Count == 1 ? Rules.Name(looked[0].Value) : $"{looked.Count} PARTS";
            _icon.color = Color.clear;
            _icon.sprite = null;
            IconBinder.Bind(_icon, real ? Icons.Real(item) : Icons.Looked(item));
            _root.SetActive(true);
        }

        private static void Follow()
        {
            float scale = _canvas.scaleFactor;
            Vector2 mouse = _mouse;
            float x = mouse.x + 20f * scale;
            if (x + Width * scale > Screen.width)
                x = mouse.x - (20f + Width) * scale;
            float y = Mathf.Max(mouse.y - 8f * scale, Height * scale);
            _panel.position = new Vector3(x, y, 0f);
        }

        private static void Build(TextMeshProUGUI like)
        {
            TMP_FontAsset font = like != null ? like.font : null;
            _root = Il2Cpp.NewObject("transMOGGED.LookTip");
            UnityEngine.Object.DontDestroyOnLoad(_root);
            _canvas = _root.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 30001;
            var scaler = _root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;

            _panel = Rect("Frame", _root.transform);
            _panel.anchorMin = _panel.anchorMax = Vector2.zero;
            _panel.pivot = new Vector2(0f, 1f);
            _panel.sizeDelta = new Vector2(Width, Height);
            Fill(_panel, Picker.Frame);

            RectTransform body = Rect("Body", _panel);
            Stretch(body, 1f, 1f, 1f, 1f);
            Fill(body, Picker.Body);

            _title = Text(body, font, 11f, Picker.TextDim, "");
            Stretch(_title.rectTransform, Padding, Padding, Height - 24f, 6f);

            RectTransform icon = Rect("Icon", body);
            Stretch(icon, Padding, Padding, 26f, 24f);
            _icon = icon.gameObject.AddComponent<Image>();
            _icon.preserveAspect = true;
            _icon.raycastTarget = false;

            _name = Text(body, font, 13f, Picker.TextMain, "");
            Stretch(_name.rectTransform, Padding, Padding, 6f, Height - 26f);
            _name.enableWordWrapping = false;
            _name.overflowMode = TextOverflowModes.Ellipsis;
            _root.SetActive(false);
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            var go = Il2Cpp.NewObject(name);
            go.transform.SetParent(parent, false);
            return Il2Cpp.Rect(go);
        }

        private static void Fill(RectTransform rect, Color color)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
        }

        private static void Stretch(RectTransform rect, float left, float right, float bottom, float top)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        private static TextMeshProUGUI Text(RectTransform parent, TMP_FontAsset font, float size, Color color, string value)
        {
            RectTransform rect = Rect("Text", parent);
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            if (font != null)
                text.font = font;
            text.text = value;
            text.fontSize = size;
            text.color = color;
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.raycastTarget = false;
            return text;
        }
    }
}
