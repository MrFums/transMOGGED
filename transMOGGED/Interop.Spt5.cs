// what tells two game objects apart: the address, as a new wrapper can be made for the same object at any time
global using Ref = System.IntPtr;
global using GameLists = Il2CppSystem.Collections.Generic;
global using GameTask = Il2CppSystem.Threading.Tasks.Task;
global using GameAction = Il2CppSystem.Action;
global using Slots = Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<EFT.InventoryLogic.Slot>;
global using ItemFilters = Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<EFT.InventoryLogic.ItemFilter>;
global using StackSlots = Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<EFT.InventoryLogic.StackSlot>;
global using MongoIds = Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<EFT.MongoID>;
global using LayoutOptions = Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<UnityEngine.GUILayoutOption>;
global using Vector3s = Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<UnityEngine.Vector3>;

using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text.Json;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using EFT.InventoryLogic;
using EFT.UI;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Transmogged
{
    // SPT 5.0: the game's objects come wrapped, and C# casts and LINQ don't work on them. So they're told apart by
    // pointer and cast with TryCast.
    internal static partial class Interop
    {
        private static readonly JsonSerializerOptions Indented = new JsonSerializerOptions { WriteIndented = true };

        public static Ref Ptr(Il2CppObjectBase obj) => obj == null ? IntPtr.Zero : obj.Pointer;

        public static Ref Ptr(IContainer container) => container.Pointer;

        public static Ref Ptr(Slot slot) => slot.Pointer;

        public static bool Same(Il2CppObjectBase a, Il2CppObjectBase b)
        {
            if (a == null || b == null)
                return a == null && b == null;
            return a.Pointer == b.Pointer;
        }

        public static bool Is<T>(Il2CppObjectBase obj) where T : Il2CppObjectBase => obj != null && obj.TryCast<T>() != null;

        public static IEnumerable<T> Items<T>(GameLists.IEnumerable<T> source) where T : Il2CppObjectBase
        {
            if (source == null)
                yield break;
            var enumerator = source.GetEnumerator();
            var plain = enumerator.Cast<Il2CppSystem.Collections.IEnumerator>();
            while (plain.MoveNext())
                yield return enumerator.Current;
        }

        public static GameObject NewObject(string name)
        {
            var types = new Il2CppReferenceArray<Il2CppSystem.Type>(1);
            types[0] = Il2CppType.Of<RectTransform>();
            return new GameObject(name, types);
        }

        public static Vector3s Vectors(int count) => new Vector3s(count);

        public static void OnClick(this Button button, Action action) => button.onClick.AddListener(action);

        public static void OnHover(this HoverTrigger hover, Action start, Action end)
        {
            hover.add_OnHoverStart((Action<PointerEventData>)(_ => start()));
            hover.add_OnHoverEnd((Action<PointerEventData>)(_ => end()));
        }

        public static void OnChange(this TMP_InputField input, Action<string> action) => input.onValueChanged.AddListener(action);

        public static GUI.WindowFunction WindowFunction(Action<int> draw) => DelegateSupport.ConvertDelegate<GUI.WindowFunction>(draw);

        public static Il2CppSystem.Enum Boxed<T>(T value) where T : struct, Enum =>
            Il2CppSystem.Enum.ToObject(Il2CppType.Of<T>(), Convert.ToInt32(value)).Cast<Il2CppSystem.Enum>();

        public static bool HasPlugin(string guid) => IL2CPPChainloader.Instance.Plugins.ContainsKey(guid);

        public static bool TryGetPlugin(string guid, out PluginInfo info) => IL2CPPChainloader.Instance.Plugins.TryGetValue(guid, out info);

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

        // every loaded Unity object of another mod's type
        public static IEnumerable<UnityEngine.Object> AllOf(Type type) => Resources.FindObjectsOfTypeAll(Il2CppType.From(type, false));

        public static T ReadJson<T>(string text) => JsonSerializer.Deserialize<T>(text);

        public static string WriteJson(object value) => JsonSerializer.Serialize(value, Indented);
    }
}
