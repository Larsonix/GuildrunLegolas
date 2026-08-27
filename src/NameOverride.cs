using System;
using HarmonyLib;
using Il2CppInterop.Runtime;
using MelonLoader;

namespace GuildrunLegolas
{
    /// <summary>
    /// Renames Hoyoung to Legolas everywhere the UI prints a hero name.
    ///
    /// The name does NOT come from LocaKey.EnglishText, which would have been the easy
    /// field to set. The UI calls GetLocalizedName(), which returns
    /// NameLocaKey.LocalizedString.GetLocalizedString(), so it goes through Unity
    /// Localization. The hero's LocaKey has an EMPTY _key and _cachedTable, so the
    /// LocalizedString addresses its entry by reference rather than by key string, and
    /// rewriting the shipped string table means walking a lot of localization internals
    /// for one word. Postfixing the two string-returning helpers is far less surface and
    /// covers every call site at once.
    ///
    /// Both targets are public static methods on concrete static classes. Each is still
    /// gated on its native declaring type NOT being an interface or abstract, because
    /// patching such a member kills the process with no managed exception (trap 10).
    ///
    /// !! The patch is allowed to silently not fire: IL2CPP inlines small methods, so a
    /// detour can report installed and never run. It counts itself so "the name did not
    /// change" can be told apart from "the patch never executed".
    /// </summary>
    internal static class NameOverride
    {
        private const string From = "Hoyoung";
        private const string To = "Legolas";

        private static int _calls;
        private static int _swaps;
        internal static bool Enabled;

        internal static string Stats => "calls=" + _calls + " swaps=" + _swaps;

        /// <summary>
        /// Turns the two counters into the sentence a reader actually needs. The three
        /// outcomes look identical from outside the game -- the hero is still called
        /// Hoyoung -- but they have nothing to do with each other, and guessing between
        /// them is what a self-check exists to stop.
        /// </summary>
        internal static string Verdict
        {
            get
            {
                if (_calls == 0)
                    return "the detour never executed, so the target was inlined by IL2CPP; " +
                        "the name stays Hoyoung and this needs a different patch target";
                if (_swaps == 0)
                    return "the detour ran but never saw the name, so this is not where the " +
                        "hero name is produced";
                return "working";
            }
        }

        internal static void Install(HarmonyLib.Harmony harmony, MelonLogger.Instance logger)
        {
            Enabled = true;
            TryPatch(harmony, logger,
                typeof(Il2CppEmber.Balancing.Extensions.BalancingLocalizationExtensions),
                "GetLocalizedName");
            TryPatch(harmony, logger,
                typeof(Il2Cppgg.leyline.unitylocalization.LocalizedStringExtensions),
                "GetLocalizedStringWithFallback");
        }

        private static void TryPatch(HarmonyLib.Harmony harmony, MelonLogger.Instance logger,
            Type declaring, string method)
        {
            try
            {
                // !! A C# `static class` compiles to IL as ABSTRACT AND SEALED, so a plain
                // IsAbstract test refuses every extension-method class -- which is exactly
                // what these two targets are, and the reason the rename silently did
                // nothing while reporting itself installed. Measured 2026-08-27:
                //   "refusing to patch BalancingLocalizationExtensions.GetLocalizedName:
                //    declaring type is an interface or abstract"
                // Trap 10 is about abstract MEMBERS, which have no body to detour. A static
                // class's methods have real bodies. The discriminator is sealed-ness: a
                // genuinely abstract class is abstract and NOT sealed; a static class is
                // abstract AND sealed and is safe.
                Il2CppSystem.Type native = Il2CppType.From(declaring);
                if (native == null || native.IsInterface || (native.IsAbstract && !native.IsSealed))
                {
                    logger.Warning(Mod.Prefix + "refusing to patch " + declaring.Name + "." +
                        method + ": declaring type is an interface or an abstract class");
                    return;
                }

                int found = 0;
                foreach (System.Reflection.MethodInfo mi in declaring.GetMethods(
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static))
                {
                    if (mi.Name != method || mi.ReturnType != typeof(string))
                        continue;
                    harmony.Patch(mi, postfix: new HarmonyMethod(
                        typeof(NameOverride).GetMethod(nameof(Swap),
                            System.Reflection.BindingFlags.NonPublic |
                            System.Reflection.BindingFlags.Static)));
                    found++;
                }
                logger.Msg(Mod.Prefix + "rename: patched " + found + " overload(s) of " +
                    declaring.Name + "." + method);
            }
            catch (Exception e)
            {
                logger.Warning(Mod.Prefix + "rename could not patch " + declaring.Name +
                    "." + method + "; the name stays vanilla: " + e.Message);
            }
        }

        private static void Swap(ref string __result)
        {
            if (!Enabled)
                return;
            _calls++;
            if (string.IsNullOrEmpty(__result) || __result.IndexOf(From, StringComparison.Ordinal) < 0)
                return;
            __result = __result.Replace(From, To);
            _swaps++;
        }

        internal static void Disable()
        {
            Enabled = false;
        }
    }
}
