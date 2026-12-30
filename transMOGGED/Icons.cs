using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using EFT.UI.DragAndDrop;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace Transmogged
{
    // never saved to disk: the game's icon cache outlives the mod
    internal static class Icons
    {
        private const int Salt = 0x7A4D06;

        private static readonly Dictionary<string, Item> Dummies = new Dictionary<string, Item>();
        private static bool _real;
        private static bool _look;
        private static Item _rendering;

        public static bool Peeking { get; set; }

        public static bool ShowLooks => Plugin.Enabled.Value && Plugin.ItemIcons.Value == IconMode.Look != Peeking;

        public static void Apply(Harmony harmony)
        {
            harmony.Patch(AccessTools.Method(typeof(ItemViewFactory), nameof(ItemViewFactory.LoadItemIcon)),
                prefix: new HarmonyMethod(typeof(Icons), nameof(LoadPrefix)));
#if SPT5
            // CloneVisibleItem itself is inlined into its callers
            harmony.Patch(AccessTools.Method(typeof(ItemExtensions), nameof(ItemExtensions.CloneItemInternal)).MakeGenericMethod(typeof(Item)),
#else
            harmony.Patch(AccessTools.Method(typeof(ItemExtensions), nameof(ItemExtensions.CloneVisibleItem)).MakeGenericMethod(typeof(Item)),
#endif
                postfix: new HarmonyMethod(typeof(Icons), nameof(ClonePostfix)));
        }

        public static ItemIcon Real(Item item)
        {
            _real = true;
            try
            {
                return ItemViewFactory.LoadItemIcon(item);
            }
            finally
            {
                _real = false;
            }
        }

        public static ItemIcon Looked(Item item)
        {
            _look = true;
            try
            {
                return ItemViewFactory.LoadItemIcon(item);
            }
            finally
            {
                _look = false;
            }
        }

        public static ItemIcon Of(ItemTemplate look)
        {
            Item dummy = Dummy(look);
            return dummy != null ? ItemViewFactory.LoadItemIcon(dummy) : null;
        }

        private static Item Dummy(ItemTemplate look)
        {
            string id = Rules.IdOf(look);
            if (Dummies.TryGetValue(id, out Item item))
                return item;
            try
            {
                item = Singleton<ItemFactory>.Instance.CreateItem(MongoID.Generate(false).ToString(), id, null);
            }
            catch (Exception e)
            {
                Plugin.Log.LogDebug($"No icon for {id}: {e.Message}");
            }
            Dummies[id] = item;
            return item;
        }

        private static bool LoadPrefix(Item item, ref ItemIcon __result)
        {
            try
            {
                if (_real || !(_look || ShowLooks))
                    return true;
                List<KeyValuePair<Item, ItemTemplate>> looked = Badges.Looked(item);
                if (looked.Count == 0 || !AllLoaded(looked))
                    return true;
                __result = Render(item, looked);
                return false;
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Couldn't draw the look icon of {item?.StringTemplateId}: {e.Message}");
                return true;
            }
        }

        // a model that isn't loaded renders as the real item and sticks in the cache
        private static bool AllLoaded(List<KeyValuePair<Item, ItemTemplate>> looked)
        {
            bool loaded = true;
            foreach (KeyValuePair<Item, ItemTemplate> pair in looked)
            {
                // Current asks for whatever is missing
                if (!Visuals.Current(pair.Key, out _))
                    loaded = false;
            }
            return loaded;
        }

        private static ItemIcon Render(Item item, List<KeyValuePair<Item, ItemTemplate>> looked)
        {
            ItemIconCreator creator = Singleton<ItemIconCreator>.Instance;
            int hash = Hash(item, looked);
            bool inRaid = InGameStatus.InRaid;
            if (creator.TryGetCachedIcon(hash, out ItemIcon cached) && (inRaid || !cached.IsGeneratedInRaid))
                return cached;

#if SPT5
            var icon = new ItemIcon(hash, inRaid);
#else
            var icon = new ItemIcon(hash) { IsGeneratedInRaid = inRaid };
#endif
            IntVec2 size = ItemViewFactory.GetCellPixelSize(item.CalculateCellSize());
            _rendering = item;
            try
            {
                if (!Camo.FillIcon(creator, icon, item, size))
                {
                    var drawing = creator.FillIconWithNewSpriteAsync(icon, item, size, false, true);
#if SPT41
                    drawing.HandleExceptions();
#endif
                }
            }
            finally
            {
                _rendering = null;
            }
            return icon;
        }

        private static int Hash(Item item, List<KeyValuePair<Item, ItemTemplate>> looked)
        {
            unchecked
            {
                int hash = IconsHash.GetItemHash(item) ^ Salt;
                foreach (KeyValuePair<Item, ItemTemplate> pair in looked)
                    hash += Rules.Hash(pair.Key.StringTemplateId) * 397 ^ Rules.Hash(Rules.IdOf(pair.Value));
                return hash;
            }
        }

        // the clone happens synchronously inside the Fill call
        private static void ClonePostfix(Item originalItem, Item __result)
        {
            try
            {
                if (_rendering != null && Interop.Same(_rendering, originalItem))
                    Looks.Link(originalItem, __result);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Couldn't put the looks on an icon: {e.Message}");
            }
        }
    }

    // puts an icon in its picture once the game has drawn it
    internal static class IconBinder
    {
        private const float CheckAgain = 0.5f;

        private sealed class Bound
        {
            public Image Image;
            public ItemIcon Icon;
            public Color Color;
            public bool Shown;
        }

        private static readonly Dictionary<int, Bound> All = new Dictionary<int, Bound>();
        private static float _next;

        public static void Bind(Image image, ItemIcon icon) => Bind(image, icon, Color.white);

        public static void Bind(Image image, ItemIcon icon, Color color)
        {
            int id = image.GetInstanceID();
            if (icon == null)
            {
                All.Remove(id);
                return;
            }
            var bound = new Bound { Image = image, Icon = icon, Color = color };
            All[id] = bound;
            Show(bound);
        }

        // the ones still being drawn every frame, the rest now and then: an icon can be drawn again
        public static void Tick()
        {
            if (All.Count == 0)
                return;
            bool all = Time.realtimeSinceStartup >= _next;
            if (all)
                _next = Time.realtimeSinceStartup + CheckAgain;
            List<int> gone = null;
            foreach (KeyValuePair<int, Bound> pair in All)
            {
                if (pair.Value.Shown && !all)
                    continue;
                if (pair.Value.Image == null)
                    (gone ??= new List<int>()).Add(pair.Key);
                else
                    Show(pair.Value);
            }
            if (gone != null)
            {
                foreach (int id in gone)
                    All.Remove(id);
            }
        }

        private static void Show(Bound bound)
        {
            Sprite sprite = bound.Icon.Sprite;
            if (sprite == null)
                return;
            bound.Shown = true;
            if (bound.Image.sprite == sprite && bound.Image.color == bound.Color)
                return;
            bound.Image.sprite = sprite;
            bound.Image.color = bound.Color;
        }
    }
}
