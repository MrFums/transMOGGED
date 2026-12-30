// what tells two game objects apart: here that's the object itself
global using Ref = System.Object;
global using GameLists = System.Collections.Generic;
global using GameTask = System.Threading.Tasks.Task;
global using GameAction = System.Action;
global using Slots = EFT.InventoryLogic.Slot[];
global using ItemFilters = EFT.InventoryLogic.ItemFilter[];
global using StackSlots = EFT.InventoryLogic.StackSlot[];
global using MongoIds = EFT.MongoID[];
global using LayoutOptions = UnityEngine.GUILayoutOption[];
global using Vector3s = UnityEngine.Vector3[];

using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Bootstrap;
using EFT.UI;
using HarmonyLib;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Transmogged
{
    // SPT 4.1: the game's objects are plain .NET ones. The same calls as Interop.Spt5.cs.
    internal static partial class Interop
    {
        public static Ref Ptr(object obj) => obj;

        public static bool Same(object a, object b) => ReferenceEquals(a, b);

        // Unity's own ==, so a destroyed one is the same as none
        public static bool Same(UnityEngine.Object a, UnityEngine.Object b) => a == b;

        public static bool Is<T>(object obj) where T : class => obj is T;

        public static T TryCast<T>(this object obj) where T : class => obj as T;

        public static T Cast<T>(this object obj) where T : class => (T)obj;

        public static IEnumerable<T> Items<T>(IEnumerable<T> source) => source ?? Array.Empty<T>();

        public static GameObject NewObject(string name) => new GameObject(name, typeof(RectTransform));

        public static Vector3s Vectors(int count) => new Vector3[count];

        public static void OnClick(this Button button, Action action) => button.onClick.AddListener(() => action());

        public static void OnHover(this HoverTrigger hover, Action start, Action end)
        {
            hover.OnHoverStart += _ => start();
            hover.OnHoverEnd += _ => end();
        }

        public static void OnChange(this TMP_InputField input, Action<string> action) => input.onValueChanged.AddListener(text => action(text));

        public static GUI.WindowFunction WindowFunction(Action<int> draw) => new GUI.WindowFunction(draw);

        public static Enum Boxed<T>(T value) where T : struct, Enum => value;

        public static bool HasPlugin(string guid) => Chainloader.PluginInfos.ContainsKey(guid);

        public static bool TryGetPlugin(string guid, out PluginInfo info) => Chainloader.PluginInfos.TryGetValue(guid, out info);

        // another mod's type, when that mod is loaded
        public static Type FindType(string assembly, string type) => AccessTools.TypeByName(type);

        // every loaded Unity object of another mod's type
        public static IEnumerable<UnityEngine.Object> AllOf(Type type) => Resources.FindObjectsOfTypeAll(type);

        public static T ReadJson<T>(string text) => JsonConvert.DeserializeObject<T>(text);

        public static string WriteJson(object value) => JsonConvert.SerializeObject(value, Formatting.Indented);

        // .NET Framework 4.7.2 doesn't have it
        public static bool Remove<TKey, TValue>(this Dictionary<TKey, TValue> from, TKey key, out TValue value) =>
            from.TryGetValue(key, out value) && from.Remove(key);
    }
}
