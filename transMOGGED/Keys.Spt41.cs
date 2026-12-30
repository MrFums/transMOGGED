using BepInEx.Configuration;
using UnityEngine;

namespace Transmogged
{
    // SPT 4.1: Unity's own Input works. The same calls as Keys.Spt5.cs.
    internal static class Keys
    {
        internal static bool Held(KeyCode key) => Input.GetKey(key);

        internal static bool Down(KeyCode key) => Input.GetKeyDown(key);

        internal static bool IsPressed(KeyboardShortcut shortcut) => shortcut.IsPressed();

        internal static bool MouseHeld => Input.GetMouseButton(0);

        // where the mouse is, in Unity's screen pixels (from the bottom left)
        internal static bool Mouse(out Vector2 position)
        {
            position = Input.mousePosition;
            return true;
        }
    }
}
