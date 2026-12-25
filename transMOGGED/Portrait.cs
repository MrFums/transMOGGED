using System;
using EFT.UI;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using PlayerIcons;

namespace Transmogged
{
    // Your portrait on the trader screens. The game draws it from a copy of your gear, with new item ids, and keeps it
    // (also on disk) under a hash of the real items. So the copy gets your looks, and the hash gets them too, once
    // every look is loaded: a picture drawn while one isn't would be kept under the wrong hash for good.
    internal static class Portrait
    {
        private const int Salt = 0x5A1E7;

        private static Item _source;

        public static void Apply(Harmony harmony)
        {
            // SetPresetIcon(Profile) is inlined into this one on SPT 5.0, and nothing else uses it
            harmony.Patch(AccessTools.Method(typeof(TradingPlayerPanel), nameof(TradingPlayerPanel.Set), new[] { typeof(Profile), typeof(Profile.TraderInfo) })
                          ?? throw new MissingMethodException(nameof(TradingPlayerPanel), nameof(TradingPlayerPanel.Set)),
                prefix: new HarmonyMethod(typeof(Portrait), nameof(ProfilePrefix)),
                finalizer: new HarmonyMethod(typeof(Portrait), nameof(ProfileFinalizer)));
            harmony.Patch(AccessTools.Method(typeof(PlayerIconImage), nameof(PlayerIconImage.SetPresetIcon),
                    new[] { typeof(BodyCustomization), typeof(InventoryEquipment) }),
                prefix: new HarmonyMethod(typeof(Portrait), nameof(EquipmentPrefix)));
            harmony.Patch(AccessTools.Constructor(typeof(PlayerIconRequest), new[] { typeof(InventoryEquipment), typeof(BodyCustomization) }),
                postfix: new HarmonyMethod(typeof(Portrait), nameof(RequestPostfix)));
        }

        private static void ProfilePrefix(Profile profile) => _source = profile?.Inventory?.Equipment;

        private static void ProfileFinalizer() => _source = null;

        // the copy is made just before this, in TradingPlayerPanel.Set
        private static void EquipmentPrefix(InventoryEquipment equipment)
        {
            try
            {
                if (_source != null && equipment != null && Plugin.Enabled.Value)
                    Looks.Link(_source, equipment);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Couldn't carry looks over to your portrait: {e.Message}");
            }
        }

        private static void RequestPostfix(PlayerIconRequest __instance, InventoryEquipment equipment)
        {
            try
            {
                if (equipment == null || !Plugin.Enabled.Value)
                    return;

                int salt = 0;
                bool any = false;
                bool ready = true;
                foreach (Item item in Il2Cpp.SlotItems(equipment))
                {
                    if (!Looks.TryGet(item, out string templateId))
                        continue;
                    unchecked
                    {
                        if (Looks.IsHidden(item))
                        {
                            salt += Rules.Hash(item.StringTemplateId) * 397 ^ Rules.Hash(Looks.Hidden);
                            any = true;
                            continue;
                        }
                        ItemTemplate look = Rules.Template(templateId);
                        if (look == null || !Rules.Fits(item, look))
                            continue;
                        if (!Visuals.Current(item, out _))
                        {
                            ready = false;
                            continue;
                        }
                        salt += Rules.Hash(item.StringTemplateId) * 397 ^ Rules.Hash(Rules.IdOf(look));
                        any = true;
                    }
                }

                if (!ready)
                {
                    // drawn with the real gear this time; the looks are loading for next time
                    Looks.Unlink(equipment);
                    return;
                }
                if (any)
                    __instance.hash = unchecked(__instance.hash ^ (Salt + salt * 31));
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Couldn't put your looks on your portrait: {e.Message}");
            }
        }
    }
}
