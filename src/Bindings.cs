using System;
using System.Reflection;
using System.Text;
using Il2CppEmber.Balancing.Sheets.Characters;
using Il2CppEmber.Simulation.UnityRuntime.Entities.View;
using Il2Cppgg.leyline.balancing.Sheets;
using MelonLoader;
using UnityEngine;

namespace GuildrunLegolas
{
    internal static class Bindings
    {
        private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Instance | BindingFlags.Static;

        internal static bool RunBootSelfCheck(MelonLogger.Instance logger)
        {
            bool ok = true;
            var report = new StringBuilder();
            report.AppendLine(Mod.Prefix + "boot self-check");
            report.AppendLine("  modVersion=" + Mod.Version);
            report.AppendLine("  Application.version=" + SafeValue(() => Application.version, ref ok));
            report.AppendLine("  Application.unityVersion=" + SafeValue(() => Application.unityVersion, ref ok));

            CheckType(report, typeof(Il2CppEmber.Balancing.EmberBalancing), ref ok);
            CheckProperty(report, typeof(Il2CppEmber.Balancing.EmberBalancing), "Instance", ref ok);

            CheckType(report, typeof(BalancingSheetHolder), ref ok);
            CheckType(report, typeof(BalancingSheetHolder<>), ref ok);
            CheckField(report, typeof(BalancingSheetHolder<>), "_Entries_k__BackingField", ref ok);

            CheckType(report, typeof(CharacterEntry), ref ok);
            CheckProperty(report, typeof(CharacterEntry), "Title", ref ok);
            CheckProperty(report, typeof(CharacterEntry), "VisualConfig", ref ok);

            CheckType(report, typeof(CharacterVisualConfig), ref ok);
            CheckProperty(report, typeof(CharacterVisualConfig), "Prefab", ref ok);
            CheckProperty(report, typeof(CharacterVisualConfig), "PrefabsPerRank", ref ok);
            CheckProperty(report, typeof(CharacterVisualConfig), "ProjectilePrefab", ref ok);
            CheckField(report, typeof(CharacterVisualConfig), "_Prefab_k__BackingField", ref ok);
            CheckField(report, typeof(CharacterVisualConfig), "_PrefabsPerRank_k__BackingField", ref ok);

            CheckType(report, typeof(EntityView), ref ok);
            report.Append("  verdict=").Append(ok ? "PASS" : "FAIL");
            logger.Msg(report.ToString());
            return ok;
        }

        private static void CheckType(StringBuilder report, Type type, ref bool ok)
        {
            bool found = type != null;
            ok &= found;
            report.Append("  type ").Append(type?.FullName ?? "<null>")
                .Append('=').AppendLine(found ? "OK" : "MISSING");
        }

        private static void CheckProperty(StringBuilder report, Type type, string name, ref bool ok)
        {
            PropertyInfo property = null;
            try { property = type?.GetProperty(name, Any); }
            catch { }
            bool found = property != null;
            ok &= found;
            report.Append("  member ").Append(type?.FullName ?? "<null>").Append('.')
                .Append(name).Append('=').AppendLine(found ? "OK" : "MISSING");
        }

        // Accepts EITHER a property or a field, deliberately.
        //
        // The first version asked GetField only, and reported three members MISSING that
        // are in fact present and were verified in the interop dump before this mod was
        // written: _Entries_k__BackingField, _Prefab_k__BackingField and
        // _PrefabsPerRank_k__BackingField. Il2CppInterop emits a game's private backing
        // FIELD as a public PROPERTY on the proxy that does the pointer arithmetic for
        // you, so GetField finds nothing and the whole mod refused to run.
        //
        // The question a boot check must ask is "can I reach this member", not "is it
        // spelled as a field". A check that fails for a reason unrelated to what it
        // grades is not a stricter check, it is a broken one.
        private static void CheckField(StringBuilder report, Type type, string name, ref bool ok)
        {
            string kind = null;
            try
            {
                if (type?.GetProperty(name, Any) != null) kind = "property";
                else if (type?.GetField(name, Any) != null) kind = "field";
            }
            catch { }
            bool found = kind != null;
            ok &= found;
            report.Append("  member ").Append(type?.FullName ?? "<null>").Append('.')
                .Append(name).Append('=')
                .AppendLine(found ? "OK (" + kind + ")" : "MISSING");
        }

        private static string SafeValue(Func<string> read, ref bool ok)
        {
            try
            {
                return read() ?? "<null>";
            }
            catch (Exception e)
            {
                ok = false;
                return "<unreadable: " + e.Message + ">";
            }
        }
    }
}
