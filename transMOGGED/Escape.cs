using EFT.InputSystem;
using HarmonyLib;
using UnityEngine;

namespace Transmogged
{
    // Esc closes the look picker and nothing else. The game reads its keys on its own, so without this the same press
    // would also close the inventory behind it.
    internal static class Escape
    {
        private static bool _ours;

        public static void Apply(Harmony harmony)
        {
            // it reads them in one or the other, by a setting
            var prefix = new HarmonyMethod(typeof(Escape), nameof(Prefix));
            harmony.Patch(AccessTools.Method(typeof(InputManager), nameof(InputManager.Update)), prefix: prefix);
            harmony.Patch(AccessTools.Method(typeof(InputManager), nameof(InputManager.FixedUpdate)), prefix: prefix);
        }

        // the game's input waits from the press until the key is up again, also when the picker is gone by then
        private static bool Prefix()
        {
            if (!_ours && !Picker.IsOpen && !SpotlightPicker.IsOpen)
                return true;
            _ours = Keys.Held(KeyCode.Escape);
            return !_ours;
        }
    }
}
