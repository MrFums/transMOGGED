using System.Collections.Generic;
using System;
#if SPT5
using BepInEx.Unity.IL2CPP.Configuration;
#else
using BepInEx.Configuration;
#endif
using EFT.InventoryLogic;
using EFT.UI.DragAndDrop;
using EFT;
using HarmonyLib;
using TMPro;
using UnityEngine.UI;
using UnityEngine;

namespace Transmogged
{
    // the marks themselves are in Badges.Spt5.cs and Badges.Spt41.cs
    internal static partial class Badges
    {
        private const string BadgeName = "transMOGGED.Badge";

        // by address: the game hands out a new wrapper for the same view every time
        private static readonly Dictionary<Ref, ItemView> Views = new Dictionary<Ref, ItemView>();
        private static readonly Dictionary<Ref, ItemView> Marked = new Dictionary<Ref, ItemView>();

        public static void Apply(Harmony harmony)
        {
            var target = AccessTools.Method(typeof(ItemView), nameof(ItemView.NewItemView))
                         ?? throw new MissingMethodException(nameof(ItemView), nameof(ItemView.NewItemView));
            harmony.Patch(target, postfix: new HarmonyMethod(typeof(Badges), nameof(Postfix)));
        }

        private static void Postfix(ItemView __instance)
        {
            Views[Interop.Ptr(__instance)] = __instance;
            Guarded(__instance, false);
            Added(__instance);
        }

        public static void Refresh()
        {
            foreach (ItemView view in Alive(Views))
                Guarded(view, true);
        }

        private static List<ItemView> Alive(Dictionary<Ref, ItemView> views)
        {
            var alive = new List<ItemView>(views.Count);
            List<Ref> gone = null;
            foreach (KeyValuePair<Ref, ItemView> view in views)
            {
                if (view.Value != null)
                    alive.Add(view.Value);
                else
                    (gone ??= new List<Ref>()).Add(view.Key);
            }
            if (gone != null)
            {
                foreach (Ref key in gone)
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
            bool wasMarked = Marked.ContainsKey(Interop.Ptr(view));
            if (marked)
                Marked[Interop.Ptr(view)] = view;
            else
                Marked.Remove(Interop.Ptr(view));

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

            Upkeep();
            LookTip.Update(Marked.Values, BadgeName);
        }

        private static bool ShowsLook(Item item)
        {
            if (item == null)
                return false;
            if (Looks.IsHidden(item))
                return true;
            Item parent = item.CurrentAddress?.Container?.TryCast<Slot>()?.ParentItem;
            if (!Interop.Is<Mod>(parent) && !Interop.Is<Weapon>(parent))
                return Looked(item).Count > 0;
            return Looks.TryGet(item, out string templateId) && Rules.Fits(item, Rules.Template(templateId));
        }

        public static List<KeyValuePair<Item, ItemTemplate>> Looked(Item item)
        {
            var result = new List<KeyValuePair<Item, ItemTemplate>>();
            if (item == null)
                return result;
            foreach (Item each in Interop.SlotItems(item))
            {
                if (!Looks.TryGet(each, out string templateId))
                    continue;
                ItemTemplate look = Rules.Template(templateId);
                if (look != null && Rules.Fits(each, look))
                    result.Add(new KeyValuePair<Item, ItemTemplate>(each, look));
            }
            return result;
        }
    }

    internal static class LookTip
    {
        private const float Width = 196f;
        private const float Height = 132f;
        private const float Padding = 8f;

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

            if (!Interop.Same(hovered, _waiting))
            {
                _waiting = hovered;
                _since = Time.unscaledTime;
            }
            if (hovered != null && !Interop.Same(hovered, _shown) && Time.unscaledTime - _since < Badges.Dwell)
                hovered = null;

            if (!Interop.Same(hovered, _shown))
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
            RectTransform tag = Interop.Rect(view.transform.Find(tagName));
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
            return Math.Min(Math.Min(at.x - rect.xMin, rect.xMax - at.x), Math.Min(at.y - rect.yMin, rect.yMax - at.y)) <= Badges.Rim;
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
            _root = Interop.NewObject("transMOGGED.LookTip");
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
            var go = Interop.NewObject(name);
            go.transform.SetParent(parent, false);
            return Interop.Rect(go);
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
