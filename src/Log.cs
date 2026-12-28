using System.Collections.Generic;
using UnityEngine;

namespace PackageAnimation
{
    internal static class Log
    {
        private const string Mark = "[PackageAnimation] ";

        private static readonly HashSet<string> Said = new HashSet<string>();

        internal static void Write(string text) => Debug.Log(Mark + text);

        internal static void Problem(string text) => Debug.LogWarning(Mark + text);

        /// <summary>For what would be said again for every building.</summary>
        internal static void Once(string text)
        {
            if (Said.Add(text)) Problem(text);
        }

        internal static void Forget() => Said.Clear();
    }
}
