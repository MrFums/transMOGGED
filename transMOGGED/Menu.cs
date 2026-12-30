using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.CameraControl;
using EFT.InventoryLogic;
using EFT.UI;
using HarmonyLib;
using UnityEngine;

namespace Transmogged
{
    internal static class Menu
    {
        private const string EntryId = "transmogged.pick";
        private const float MyIdEvery = 1f;

        public static IEftSession Session => Singleton<ClientApplication<IEftSession>>.Instance?.GetClientBackEndSession();

        private static string _myId;
        private static float _nextMyId;

        // your PMC's profile, asked for once a second: it's needed for every item model
        public static string MyId
        {
            get
            {
                float now = Time.realtimeSinceStartup;
                if (now >= _nextMyId)
                {
                    _nextMyId = now + MyIdEvery;
                    _myId = Session?.Profile?.ProfileId ?? _myId;
                }
                return _myId;
            }
        }

#if SPT5
        // The hideout and a visit to a trader are game worlds too, not raids. The game keeps the trader's world as the
        // current one after you leave, until the next raid. Their type alone doesn't tell: with Fika installed they come
        // out as plain ClientLocalGameWorlds, so the world is also compared with the ones the game's own controllers hold.
        public static bool InRaid
        {
            get
            {
                if (!Singleton<GameWorld>.Instantiated)
                    return false;
                GameWorld world = Singleton<GameWorld>.Instance;
                if (world == null || Interop.Is<HideoutGameWorld>(world) || Interop.Is<NarrateGameWorld>(world))
                    return false;

                TarkovApplication app = Singleton<ClientApplication<IEftSession>>.Instance?.TryCast<TarkovApplication>();
                return !Interop.Same(world, app?.HideoutControllerAccess?._hideoutGameLoader?._hideoutGameWorld)
                       && world.Pointer != TraderWorld(app?.NarrateControllerAccess);
            }
        }

        private static IntPtr _traderWorldField;

        // read by its pointer: the field says NarrateGameWorld, which isn't what it holds with Fika installed
        private static IntPtr TraderWorld(TarkovApplication.NarrateController visits)
        {
            if (visits == null)
                return IntPtr.Zero;
            if (_traderWorldField == IntPtr.Zero)
                _traderWorldField = Il2CppInterop.Runtime.IL2CPP.GetIl2CppField(Il2CppInterop.Runtime.Il2CppClassPointerStore<TarkovApplication.NarrateController>.NativeClassPtr, "_gameWorld");
            return System.Runtime.InteropServices.Marshal.ReadIntPtr(visits.Pointer + (int)Il2CppInterop.Runtime.IL2CPP.il2cpp_field_get_offset(_traderWorldField));
        }
#else
        public static bool InRaid => Singleton<GameWorld>.Instantiated && !(Singleton<GameWorld>.Instance is HideoutGameWorld);
#endif

        // what your PMC wears right now; null in a raid you're in as a scav
        public static Item Equipment
        {
            get
            {
                if (!InRaid)
                    return Session?.Profile?.Inventory?.Equipment;
                Player player = Singleton<GameWorld>.Instance.MainPlayer;
                return player != null && player.ProfileId == MyId ? player.Profile?.Inventory?.Equipment : null;
            }
        }

        // the hideout's game world stays loaded after you leave it
        private static bool _inWorld;

        public static bool CanPick => !_inWorld && !InRaid;

        // the swap icons key may do something else in raid, so it only swaps icons with the inventory open
        public static bool CanPeek => CanPick || (MonoBehaviourSingleton<CommonUI>.Instantiated
                                                  && MonoBehaviourSingleton<CommonUI>.Instance.InventoryScreen.isActiveAndEnabled);

        private static Sprite Icon
        {
            get
            {
                try
                {
                    return EFTHardSettings.Instance?.StaticIcons?.GetAttributeIcon(Interop.Boxed(EItemAttributeId.ArmorType));
                }
                catch
                {
                    return null;
                }
            }
        }

        public static void Apply(Harmony harmony)
        {
#if SPT5
            var arguments = new[] { typeof(ItemContext) };
#else
            var arguments = new[] { typeof(ItemContext), typeof(Action) };
#endif
            var target = AccessTools.Method(typeof(ItemUiContext), nameof(ItemUiContext.GetItemContextInteractions), arguments)
                         ?? throw new MissingMethodException(nameof(ItemUiContext), nameof(ItemUiContext.GetItemContextInteractions));
            harmony.Patch(target, postfix: new HarmonyMethod(typeof(Menu), nameof(Postfix)));

#if SPT5
            PlayerCameraController.add_OnPlayerCameraControllerCreated((Action<PlayerCameraController, Camera>)((_, __) => _inWorld = true));
            PlayerCameraController.add_OnPlayerCameraControllerDestroyed((Action)(() => _inWorld = false));
#else
            PlayerCameraController.OnPlayerCameraControllerCreated += (_, __) => _inWorld = true;
            PlayerCameraController.OnPlayerCameraControllerDestroyed += () => _inWorld = false;
#endif

            Plugin.Try("move Transmog up the menu, it stays at the bottom", () =>
            {
                var button = AccessTools.Method(typeof(InteractionButtonsContainer), nameof(InteractionButtonsContainer.CreateContextButton),
                                 new[]
                                 {
                                     typeof(string), typeof(string), typeof(SimpleContextMenuButton), typeof(RectTransform), typeof(Sprite),
                                     typeof(GameAction), typeof(GameAction), typeof(bool), typeof(bool)
                                 })
                             ?? throw new MissingMethodException(nameof(InteractionButtonsContainer), nameof(InteractionButtonsContainer.CreateContextButton));
                var dynamic = AccessTools.Method(typeof(InteractionButtonsContainer), nameof(InteractionButtonsContainer.CreateDynamicContextButton));
                harmony.Patch(button, postfix: new HarmonyMethod(typeof(Menu), nameof(ButtonPostfix)));
                harmony.Patch(dynamic, postfix: new HarmonyMethod(typeof(Menu), nameof(DynamicPostfix)));
            });
        }

        private static Transform _discard;

        private static void ButtonPostfix(string key, SimpleContextMenuButton __result)
        {
            if (key == nameof(EItemInfoButton.Discard) && __result != null)
                _discard = __result.Transform;
        }

        private static void DynamicPostfix(InteractionButtonsContainer __instance, DynamicContextInteraction interaction)
        {
            try
            {
                if (interaction?.Id != EntryId)
                    return;
                RectTransform container = __instance._buttonsContainer;
                if (container == null || container.childCount == 0 || _discard == null || _discard.parent != container)
                    return;

                Transform entry = container.GetChild(container.childCount - 1);
                if (entry == _discard)
                    return;
                int index = _discard.GetSiblingIndex();
                if (index > 0 && container.GetChild(index - 1).GetComponent<SimpleContextMenuButton>() == null)
                    index--;
                entry.SetSiblingIndex(index);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Couldn't move Transmog up the menu: {e.Message}");
            }
        }

#if SPT5
        private static void Postfix(ItemUiContext __instance, ItemContext itemContext, ContextInteractions<EItemInfoButton> __result) =>
            AddEntry(itemContext, __result, () => __instance.ContextMenu?.Close());
#else
        private static void Postfix(ItemUiContext __instance, ItemContext itemContext, Action closeAction,
            ContextInteractions<EItemInfoButton> __result) => AddEntry(itemContext, __result, closeAction ?? __instance.ContextMenu.Close);
#endif

        private static void AddEntry(ItemContext itemContext, ContextInteractions<EItemInfoButton> menu, Action close)
        {
            try
            {
                Item item = itemContext?.Item;
                // PIT FireTeam's teammate loadout screen shows its gear as during matching
                if (menu == null || item == null || !CanPick
                    || (itemContext.ViewType != EItemViewType.Inventory && itemContext.ViewType != EItemViewType.InventoryDuringMatching))
                    return;
                if (!Rules.CanTransmog(item) || !IsMine(item))
                    return;

                var old = new List<string>();
                foreach (DynamicContextInteraction each in Interop.Items(menu.DynamicInteractions))
                {
                    if (each.Id == EntryId)
                        old.Add(each.Key);
                }
                foreach (string key in old)
                    menu.RemoveDynamicInteraction(key);

                Action open = () =>
                {
                    close();
                    Picker.Open(item);
                };
#if SPT5
                menu.AddDynamicInteraction(EntryId, "Transmog", open, Icon, null, null);
#else
                menu.method_2(EntryId, "Transmog", open, Icon);
#endif
            }
            catch (Exception e)
            {
                Plugin.Log.LogError($"Couldn't add Transmog to the menu: {e}");
            }
        }

        public static bool IsMine(Item item)
        {
            IEftSession session = Session;
            if (session == null)
                return false;
            Item root = Root(item);
            return Owns(session.Profile, root) || Owns(session.ProfileOfPet, root);
        }

        // on your PMC or in your stash. Slot looks and looks for all magazines are only for those.
        public static bool IsMain(Item item)
        {
            Inventory inventory = Session?.Profile?.Inventory;
            if (item == null || inventory == null)
                return false;
            Item root = Root(item);
            return Interop.Same(root, inventory.Equipment) || Interop.Same(root, inventory.Stash);
        }

        // every magazine on your PMC and in your stash
        public static List<Item> Magazines()
        {
            var magazines = new List<Item>();
            Inventory inventory = Session?.Profile?.Inventory;
            foreach (Item root in new Item[] { inventory?.Equipment, inventory?.Stash })
            {
                foreach (Item item in Interop.AllItems(root))
                {
                    if (Rules.KindOf(item.Template) == Kind.Magazine)
                        magazines.Add(item);
                }
            }
            return magazines;
        }

        // GetRootItem stops at unmerged parents, like a backpack in its slot
        private static Item Root(Item item)
        {
            Item root = item;
            for (int depth = 0; depth < 64; depth++)
            {
                Item parent = root.CurrentAddress?.Container?.ParentItem;
                if (parent == null || Interop.Same(parent, root))
                    break;
                root = parent;
            }
            return root;
        }

        // your own gear and stash, or a copy of them kept by your profile, like PIT FireTeam's teammate loadout screen
        private static bool Owns(Profile profile, Item root)
        {
            Inventory inventory = profile?.Inventory;
            if (inventory == null)
                return false;
            if (Interop.Same(root, inventory.Equipment) || Interop.Same(root, inventory.Stash))
                return true;
            return (Interop.Is<InventoryEquipment>(root) || Interop.Is<Stash>(root))
                   && root.Owner?.TryCast<ItemController>()?.ID == profile.ProfileId;
        }
    }
}
