using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Comfort.Common;
using Diz.DependencyManager;
using Diz.Jobs;
using Diz.Resources;
using EFT;
using EFT.AssetsManager;
using EFT.InventoryLogic;
using EFT.UI.WeaponModding;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace Transmogged
{
    internal static class Visuals
    {
        private const float RetryAfter = 60f;

        private static readonly HashSet<string> Loading = new HashSet<string>();
        private static readonly Dictionary<string, float> FailedUntil = new Dictionary<string, float>();
        private static readonly List<DependencyGraph<IEasyBundle>.Token> Held = new List<DependencyGraph<IEasyBundle>.Token>();
        // by address: the game hands out a new wrapper for the same window every time
        private static readonly Dictionary<IntPtr, KeyValuePair<WeaponPreview, Item>> Previews = new Dictionary<IntPtr, KeyValuePair<WeaponPreview, Item>>();
        private static readonly List<Load> Loads = new List<Load>();
        private static readonly Queue<ResourceKey> Wanted = new Queue<ResourceKey>();
        private static readonly HashSet<string> Dirty = new HashSet<string>();
        private static readonly Dictionary<int, GameObject> HiddenModels = new Dictionary<int, GameObject>();
        private static bool _refreshAll;
        private static float _nextPreload;

        private sealed class Load
        {
            public string Path;
            public Il2CppSystem.Threading.Tasks.Task Task;
            public DependencyGraph<IEasyBundle>.Token Token;
        }

        public static void Apply(Harmony harmony)
        {
            MethodInfo prefab = AccessTools.PropertyGetter(typeof(Item), nameof(Item.Prefab))
                                ?? throw new MissingMethodException(nameof(Item), nameof(Item.Prefab));
            harmony.Patch(prefab, postfix: new HarmonyMethod(typeof(Visuals), nameof(PrefabPostfix)));

            MethodInfo paths = AccessTools.Method(typeof(Profile), nameof(Profile.GetAllPrefabPaths))
                               ?? throw new MissingMethodException(nameof(Profile), nameof(Profile.GetAllPrefabPaths));
            harmony.Patch(paths, postfix: new HarmonyMethod(typeof(Visuals), nameof(PrefabPathsPostfix)));

            Plugin.Try("hook the lobby preview, it shows your real gear", () =>
                harmony.Patch(AccessTools.Method(typeof(Profile), nameof(Profile.GetVisualEquipmentState)),
                    postfix: new HarmonyMethod(typeof(Visuals), nameof(VisualStatePostfix))));

            Plugin.Try("hook the hideout shooting range, it shows your real gear", () =>
                harmony.Patch(AccessTools.Method(typeof(HideoutPlayer), nameof(HideoutPlayer.FastForwardFromPatrol)),
                    prefix: new HarmonyMethod(typeof(Visuals), nameof(ShootingRangePrefix))));

            Plugin.Try("hook the inspect preview, it updates when reopened", () =>
                harmony.Patch(AccessTools.Method(typeof(WeaponPreview), nameof(WeaponPreview.SetupItemPreview)),
                    postfix: new HarmonyMethod(typeof(Visuals), nameof(PreviewPostfix))));

            Plugin.Try("hook worn gear, hidden items still show", () =>
            {
                // last, so Camo And Stickers has put its decals on skinned gear by then
                harmony.Patch(AccessTools.Method(typeof(PlayerBody.SlotView), nameof(PlayerBody.SlotView.CreateAndParent)),
                    postfix: new HarmonyMethod(typeof(Visuals), nameof(HidePostfix)) { priority = Priority.Last });
                harmony.Patch(AccessTools.Method(typeof(PlayerBody.SlotView), nameof(PlayerBody.SlotView.DestroyCurrentModel)),
                    prefix: new HarmonyMethod(typeof(Visuals), nameof(UnhidePrefix)));
                foreach (MethodInfo pool in AccessTools.GetDeclaredMethods(typeof(AssetPoolObject)))
                {
                    if (pool.Name == nameof(AssetPoolObject.ReturnToPool) && pool.GetParameters().FirstOrDefault()?.ParameterType == typeof(AssetPoolObject))
                        harmony.Patch(pool, prefix: new HarmonyMethod(typeof(Visuals), nameof(PoolPrefix)));
                }
            });

            // bots, and other players in Fika, are culled: their renderers are turned off out of view and on again in it.
            // The override sets them after calling the base, so the postfix goes on the override.
            Plugin.Try("hook culling, hidden gear on bots and other players shows when they come into view", () =>
                harmony.Patch(AccessTools.Method(typeof(OfflinePlayerCulling), nameof(OfflinePlayerCulling.ApplyVisibleState)),
                    postfix: new HarmonyMethod(typeof(Visuals), nameof(CullingPostfix))));

            // Fika culls bodies on its own. Found by name: a Fika type in this assembly breaks WTT's GetTypes()
            Type corpseCulling = Il2Cpp.FindType("Fika.Core", "Fika.Core.Main.ObservedClasses.ObservedCorpseCulling");
            if (corpseCulling != null)
            {
                Plugin.Try("hook Fika's body culling, hidden gear on bodies shows when they come into view", () =>
                    harmony.Patch(AccessTools.Method(corpseCulling, "ChangeRendererState")
                                  ?? throw new MissingMethodException(corpseCulling.Name, "ChangeRendererState"),
                        postfix: new HarmonyMethod(typeof(Visuals), nameof(CorpseCullingPostfix))));
            }

            Looks.Changed += ids =>
            {
                foreach (string id in ids)
                    Dirty.Add(id);
            };
        }

        private static void PrefabPostfix(Item __instance, ref ResourceKey __result)
        {
            try
            {
                if (Plugin.Enabled.Value && Current(__instance, out ItemTemplate look))
                    __result = look.Prefab;
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Look for {__instance?.Id} failed, showing the real model: {e}");
            }
        }

        // the look the item's model shows right now: a look that isn't loaded yet is asked for, and the real model
        // shows until it is
        public static bool Current(Item item, out ItemTemplate look)
        {
            look = null;
            if (!Looks.TryGet(item, out string templateId))
                return false;

            ItemTemplate candidate = Rules.Template(templateId);
            if (candidate == null || !Rules.Fits(item, candidate))
                return false;

            if (!Ready(candidate.Prefab))
            {
                Want(candidate.Prefab);
                return false;
            }
            // gear with mods on borrows their bones from the real model, so that has to be loaded too
            if (Rules.IsGear(Rules.KindOf(item)) && Rules.HasMods(item) && !BundleLoaded(Rules.PathOf(item.Template)))
            {
                if (Rules.HasModel(item.Template))
                    Want(item.Template.Prefab);
                return false;
            }
            look = candidate;
            return true;
        }

        private static void HidePostfix(PlayerBody.SlotView __instance, GameObject model)
        {
            try
            {
                if (Plugin.Enabled.Value && model != null)
                    HideIn(__instance, model, unpaint: true);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Couldn't hide worn gear: {e.Message}");
            }
        }

        // culling turns every renderer of a bot's or another player's body back on when it comes into view, so the
        // hidden gear is hidden again after it
        private static void CullingPostfix(OfflinePlayerCulling __instance) => HideAgain(__instance?._player?.PlayerBody);

        private static void CorpseCullingPostfix(object __instance)
        {
            _corpse ??= AccessTools.Field(__instance.GetType(), "_observedPlayer");
            HideAgain((_corpse?.GetValue(__instance) as Player)?.PlayerBody);
        }

        private static FieldInfo _corpse;

        private static void HideAgain(PlayerBody body)
        {
            try
            {
                if (!Plugin.Enabled.Value || body == null)
                    return;
                foreach (PlayerBody.SlotView view in Views(body))
                {
                    if (view.Model != null)
                        HideIn(view, view.Model, unpaint: false);
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Couldn't hide gear again after culling: {e.Message}");
            }
        }

        private static List<PlayerBody.SlotView> Views(PlayerBody body)
        {
            var views = new List<PlayerBody.SlotView>();
            var all = body.SlotViews;
            int count = all?.Count ?? 0;
            for (int i = 0; i < count; i++)
            {
                PlayerBody.SlotView view = all.GetByIndex(i);
                if (view != null)
                    views.Add(view);
            }
            return views;
        }

        private static void HideIn(PlayerBody.SlotView slotView, GameObject model, bool unpaint)
        {
            if (Looks.IsHidden(slotView._item))
            {
                Hide(model);
                if (unpaint)
                    Camo.Unpaint(model);
                return;
            }
            // hidden helmet parts: the mods are put on under bones of the model, and the view knows which is which
            ContainerCollectionView view = model.GetComponent<AssetPoolObject>()?.ContainerCollectionView;
            if (view == null)
                return;
            if (view.ContainerBones == null)
                return;
            foreach (ContainerCollectionView.SlotView slot in view.ContainerBones.Values)
            {
                if (slot?.ItemView != null && slot.Item != null && Looks.IsHidden(slot.Item))
                    Hide(slot.ItemView.gameObject);
            }
        }

        private static void Hide(GameObject model)
        {
            if (HiddenModels.Count > 256)
            {
                foreach (int gone in HiddenModels.Where(m => m.Value == null).Select(m => m.Key).ToList())
                    HiddenModels.Remove(gone);
            }
            HiddenModels[model.GetInstanceID()] = model;
            SetRendering(model, false);
        }

        // a mod's model goes back to the pool on its own, and the next item to use it must show
        private static void PoolPrefix(AssetPoolObject __0)
        {
            try
            {
                if (HiddenModels.Count > 0 && __0 != null && HiddenModels.Remove(__0.gameObject.GetInstanceID()))
                    SetRendering(__0.gameObject, true);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Couldn't show a model again: {e.Message}");
            }
        }

        // models go back to a pool and get reused
        private static void UnhidePrefix(PlayerBody.SlotView __instance)
        {
            try
            {
                GameObject model = __instance.Model;
                if (model == null || HiddenModels.Count == 0)
                    return;
                // its mods may be hidden without it
                HiddenModels.Remove(model.GetInstanceID());
                SetRendering(model, true);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Couldn't show a model again: {e.Message}");
            }
        }

        private static void SetRendering(GameObject model, bool on)
        {
            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
                renderer.forceRenderingOff = !on;
        }

        private static void PrefabPathsPostfix(Profile __instance, ref Il2CppSystem.Collections.Generic.IEnumerable<ResourceKey> __result)
        {
            try
            {
                if (!Plugin.Enabled.Value || __result == null)
                    return;
                List<ResourceKey> looks = LookResources(__instance);
                if (looks.Count == 0)
                    return;
                var all = new Il2CppSystem.Collections.Generic.List<ResourceKey>();
                foreach (ResourceKey key in Il2Cpp.Items(__result))
                    all.Add(key);
                foreach (ResourceKey key in looks)
                    all.Add(key);
                __result = all.Cast<Il2CppSystem.Collections.Generic.IEnumerable<ResourceKey>>();
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Couldn't load looks with the raid, they load during it: {e.Message}");
            }
        }

        private static List<ResourceKey> LookResources(Profile profile)
        {
            var keys = new List<ResourceKey>();
            Item equipment = profile?.Inventory?.Equipment;
            if (equipment == null)
                return keys;

            string id = profile.ProfileId;
            var templates = new HashSet<string>();
            foreach (Item item in Il2Cpp.AllItems(equipment))
            {
                if (Looks.TryGetFor(id, item, out string templateId))
                    templates.Add(templateId);
            }
            // what you loot into a slot with a look gets it during the raid
            if (id == Menu.MyId)
                templates.UnionWith(Kept.Templates());
            foreach (string templateId in templates)
            {
                ItemTemplate look = Rules.Template(templateId);
                if (Rules.HasModel(look))
                    keys.AddRange(Il2Cpp.Items(look.AllResources));
            }
            return keys;
        }

        private static void VisualStatePostfix(Profile __instance, bool firstLevelItemsOnly, PlayerVisualRepresentation __result)
        {
            try
            {
                if (firstLevelItemsOnly)
                    Looks.Link(__instance?.Inventory?.Equipment, __result?.Equipment);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Couldn't carry looks over to the preview: {e.Message}");
            }
        }

        private static void ShootingRangePrefix(HideoutPlayer __instance)
        {
            try
            {
                Item original = __instance?.OriginalInventory?.Inventory?.Equipment;
                Item copy = __instance?.ShootingRangeInventory?.Inventory?.Equipment;
                if (original == null || copy == null || Il2Cpp.Same(original, copy))
                    return;
                Looks.Link(original, copy);
                foreach (Item item in Il2Cpp.AllItems(copy))
                    Dirty.Add(item.Id);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Couldn't carry looks over to the shooting range: {e.Message}");
            }
        }

        private static void PreviewPostfix(WeaponPreview __instance, Item item)
        {
            if (__instance == null)
                return;
            if (item == null)
                Previews.Remove(__instance.Pointer);
            else
                Previews[__instance.Pointer] = new KeyValuePair<WeaponPreview, Item>(__instance, item);
        }

        public static bool Ready(ResourceKey key)
        {
            if (key == null || string.IsNullOrEmpty(key.path) || !Singleton<ObjectsFactory>.Instantiated)
                return false;

            ObjectsFactory.Pools pools = Singleton<ObjectsFactory>.Instance.GetPools(ObjectsFactory.PoolsCategory.Raid);
            if (pools != null && pools.PoolsDictionary.TryGetValue(key, out ObjectsFactory.Pools.AssetPoolData data) && data?.Source != null)
            {
                Il2CppSystem.Threading.Tasks.Task task = data.Source.Task;
                if (!task.IsCompleted)
                    return false;
                if (!task.IsFaulted && !task.IsCanceled)
                    return true;
            }
            return BundleLoaded(key.path);
        }

        public static bool BundleLoaded(string path)
        {
            if (string.IsNullOrEmpty(path) || !Singleton<IEasyAssets>.Instantiated)
                return false;
            var nodes = Singleton<IEasyAssets>.Instance.System?.Nodes;
            if (nodes == null || !nodes.TryGetValue(path, out Node<IEasyBundle> node))
                return false;
            return Loaded(node, new HashSet<IntPtr>());
        }

        private static bool Loaded(Node<IEasyBundle> node, HashSet<IntPtr> seen)
        {
            if (node == null || !seen.Add(node.Pointer))
                return true;
            if (node.Data?.LoadState?.Value != ELoadState.Loaded)
                return false;
            Il2CppReferenceArray<Node<IEasyBundle>> dependencies = node.Dependencies;
            return dependencies == null || dependencies.All(d => Loaded(d, seen));
        }

        public static void Want(ResourceKey key)
        {
            if (FailedUntil.TryGetValue(key.path, out float until) && Time.realtimeSinceStartup < until)
                return;
            if (Loading.Add(key.path))
                Wanted.Enqueue(key);
        }

        private static void Preload()
        {
            foreach (string templateId in Looks.OwnTemplates().Union(Kept.Templates()))
            {
                ItemTemplate look = Rules.Template(templateId);
                if (Rules.HasModel(look) && !Ready(look.Prefab))
                    Want(look.Prefab);
            }
        }

        public static void Update()
        {
            if (Plugin.Enabled.Value && Time.realtimeSinceStartup >= _nextPreload && Singleton<ObjectsFactory>.Instantiated
                && Singleton<ItemFactory>.Instantiated && Menu.Session?.Profile != null && !Menu.InRaid)
            {
                _nextPreload = Time.realtimeSinceStartup + 10f;
                Preload();
            }

            while (Wanted.Count > 0)
                Start(Wanted.Dequeue());
            for (int i = Loads.Count - 1; i >= 0; i--)
                Check(i);

            if (_refreshAll || Dirty.Count > 0)
            {
                var ids = _refreshAll ? null : new HashSet<string>(Dirty);
                _refreshAll = false;
                Dirty.Clear();
                Rebuild(ids);
                Badges.Refresh();
            }
        }

        private static void Start(ResourceKey key)
        {
            var load = new Load { Path = key.path };
            try
            {
                ObjectsFactory factory = Singleton<ObjectsFactory>.Instance;
                if (factory.GetPools(ObjectsFactory.PoolsCategory.Raid) != null)
                {
                    var keys = new Il2CppSystem.Collections.Generic.List<ResourceKey>();
                    keys.Add(key);
                    load.Task = factory.LoadBundlesAndCreatePools(ObjectsFactory.PoolsCategory.Raid, ObjectsFactory.AssemblyType.Local,
                        keys.Cast<Il2CppSystem.Collections.Generic.ICollection<ResourceKey>>(), JobYieldPriority.General);
                }
                else
                {
                    // no pools yet, the game builds straight from the bundle
                    load.Token = EasyAssetsExtensions.Retain(Singleton<IEasyAssets>.Instance, load.Path, null, null);
                    load.Task = EasyAssetsExtensions.LoadBundles(load.Token);
                }
                Loads.Add(load);
            }
            catch (Exception e)
            {
                Failed(load, e.Message);
            }
        }

        // a game Task finishes on the game's side, so it's looked at once a frame
        private static void Check(int index)
        {
            Load load = Loads[index];
            try
            {
                if (load.Task != null && !load.Task.IsCompleted)
                    return;
                Loads.RemoveAt(index);
                if (load.Task != null && (load.Task.IsFaulted || load.Task.IsCanceled))
                {
                    Failed(load, load.Task.Exception?.InnerException?.Message ?? "the game couldn't load it");
                    return;
                }
                if (load.Token != null)
                    Held.Add(load.Token);
                Loading.Remove(load.Path);
                _refreshAll = true;
            }
            catch (Exception e)
            {
                Loads.Remove(load);
                Failed(load, e.Message);
            }
        }

        private static void Failed(Load load, string why)
        {
            Loading.Remove(load.Path);
            FailedUntil[load.Path] = Time.realtimeSinceStartup + RetryAfter;
            Plugin.Log.LogWarning($"Couldn't load the model {load.Path}, items using it keep their real look for now: {why}");
        }

        public static void RefreshAll() => _refreshAll = true;

        private static void Rebuild(HashSet<string> ids)
        {
            int rebuilt = 0;
            foreach (PlayerBody body in UnityEngine.Object.FindObjectsOfType<PlayerBody>())
            {
                if (body == null)
                    continue;
                foreach (PlayerBody.SlotView view in Views(body))
                {
                    Item item = view._item;
                    if (item == null || !Touches(item, ids))
                        continue;
                    try
                    {
                        view.CancelCreating();
                        view.LoadItem();
                        rebuilt++;
                    }
                    catch (Exception e)
                    {
                        Plugin.Log.LogWarning($"Couldn't rebuild the model of {item.StringTemplateId}: {e.Message}");
                    }
                }
            }

            foreach (KeyValuePair<IntPtr, KeyValuePair<WeaponPreview, Item>> entry in Previews.ToList())
            {
                WeaponPreview preview = entry.Value.Key;
                Item item = entry.Value.Value;
                if (preview == null)
                {
                    Previews.Remove(entry.Key);
                    continue;
                }
                if (!preview.isActiveAndEnabled || !Touches(item, ids))
                    continue;
                try
                {
                    preview.SetupItemPreview(item);
                    rebuilt++;
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"Couldn't refresh the item preview: {e.Message}");
                }
            }

            if (rebuilt > 0)
                Plugin.Log.LogDebug($"Rebuilt {rebuilt} models.");
        }

        private static bool Touches(Item item, HashSet<string> ids)
        {
            foreach (Item each in Il2Cpp.SlotItems(item))
            {
                if (ids == null ? Looks.TryGet(each, out _) : ids.Contains(each.Id))
                    return true;
            }
            return false;
        }
    }
}
