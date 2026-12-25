using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Unity.IL2CPP;
using EFT.InventoryLogic;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.UI;

namespace Transmogged
{
    // SPT 5.0's game is IL2CPP: its objects come wrapped, a new wrapper can be made for the same object at any time, and
    // C# casts and LINQ don't work on them. So objects are told apart by pointer and cast with TryCast.
    internal static class Il2Cpp
    {
        public static bool Same(Il2CppObjectBase a, Il2CppObjectBase b)
        {
            if (a == null || b == null)
                return a == null && b == null;
            return a.Pointer == b.Pointer;
        }

        public static bool Is<T>(Il2CppObjectBase obj) where T : Il2CppObjectBase => obj != null && obj.TryCast<T>() != null;

        public static IEnumerable<T> Items<T>(Il2CppSystem.Collections.Generic.IEnumerable<T> source) where T : Il2CppObjectBase
        {
            if (source == null)
                yield break;
            var enumerator = source.GetEnumerator();
            var plain = enumerator.Cast<Il2CppSystem.Collections.IEnumerator>();
            while (plain.MoveNext())
                yield return enumerator.Current;
        }

        // the item and everything in it
        public static IEnumerable<Item> AllItems(Item root) => root == null ? Array.Empty<Item>() : Items(root.GetAllItems());

        // the item and everything mounted on it, but nothing from its pockets or grids
        public static List<Item> SlotItems(Item root)
        {
            var items = new List<Item>();
            if (root != null)
                Mounted(root, items, 0);
            return items;
        }

        private static void Mounted(Item item, List<Item> into, int depth)
        {
            into.Add(item);
            Il2CppReferenceArray<Slot> slots = depth < 32 ? item.TryCast<CompoundItem>()?.Slots : null;
            if (slots == null)
                return;
            foreach (Slot slot in slots)
            {
                Item inside = slot?.ContainedItem;
                if (inside != null)
                    Mounted(inside, into, depth + 1);
            }
        }

        public static GameObject NewObject(string name)
        {
            var types = new Il2CppReferenceArray<Il2CppSystem.Type>(1);
            types[0] = Il2CppType.Of<RectTransform>();
            return new GameObject(name, types);
        }

        public static RectTransform Rect(GameObject go) => go == null ? null : go.transform.TryCast<RectTransform>();

        public static RectTransform Rect(Component component) => component == null ? null : component.transform.TryCast<RectTransform>();

        public static void OnClick(this Button button, Action action) => button.onClick.AddListener(action);

        // for our own pictures: the game unloads what nothing in a scene uses
        public static T Keep<T>(this T made) where T : UnityEngine.Object
        {
            made.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return made;
        }

        public static bool HasPlugin(string guid) => IL2CPPChainloader.Instance.Plugins.ContainsKey(guid);

        // another mod's type, when that mod is loaded
        public static Type FindType(string assembly, string type)
        {
            foreach (Assembly loaded in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (loaded.GetName().Name == assembly)
                    return loaded.GetType(type);
            }
            return null;
        }
    }
}
