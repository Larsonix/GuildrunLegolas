using System;
using System.IO;
using MelonLoader;
using MelonLoader.Utils;
using UnityEngine;

// The version is written ONCE, as Mod.Version below, and referenced here. Two copies of a
// version string is how a build ends up reporting one number while the zip carries another.
[assembly: MelonInfo(typeof(GuildrunLegolas.Mod), "GuildrunLegolas",
    GuildrunLegolas.Mod.Version, "Larsonix")]
[assembly: MelonGame("Leyline", "Guildrun")]

namespace GuildrunLegolas
{
    public sealed class Mod : MelonMod
    {
        internal const string Version = "1.0.0";
        internal const string Prefix = "[GuildrunLegolas] ";
        private const string CategoryName = "GuildrunLegolas";

        private static Skin _skin;

        private MelonPreferences_Entry<bool> _enabled;
        // One switch per feature, so a misbehaving piece costs ONE line in
        // UserData\MelonPreferences.cfg instead of a rebuild and a relaunch. Diagnosing
        // by rebuild-and-relaunch is what made this project painful; this dissolves it.
        internal static MelonPreferences_Entry<bool> ReplaceModel;
        internal static MelonPreferences_Entry<bool> ReplaceCardArt;
        internal static MelonPreferences_Entry<bool> RenameHero;
        internal static MelonPreferences_Entry<bool> RecolourGlow;
        private bool _inert;
        private bool _workAttempted;
        private float _readySince = -1f;

        // Nothing here needs frame resolution. Polling four times a second instead of
        // every frame keeps the mod's cost off the frame budget entirely, and readiness
        // is still measured in wall-clock seconds so the 1.0 s hold is unaffected.
        private const float PollInterval = 0.25f;
        private float _lastPoll = -999f;
        private int _ticks;
        private float _lastHeartbeat;
        private float _worstReadMs;

        // The rename patch is allowed to silently not fire, because IL2CPP inlines small
        // methods and a detour can report installed and never run. NameOverride counts
        // itself so the two cases can be told apart -- but a counter nobody reads is not
        // an instrument, so it is reported here, once, after the UI has had time to draw
        // some hero names. Reporting on teardown alone would be worse: teardown only runs
        // on a clean quit, which is exactly the run where nothing went wrong.
        private const float RenameReportDelay = 15f;
        private float _renameInstalledAt = -1f;
        private bool _renameReported;

        public override void OnInitializeMelon()
        {
            try
            {
                MelonPreferences_Category category = MelonPreferences.CreateCategory(CategoryName);
                _enabled = category.CreateEntry("Enabled", true, "Enabled");
                ReplaceModel = category.CreateEntry("ReplaceModel", true,
                    "Swap the 3D board model");
                ReplaceCardArt = category.CreateEntry("ReplaceCardArt", true,
                    "Swap the 2D card art and icons");
                RenameHero = category.CreateEntry("RenameHero", true,
                    "Show the hero as Legolas instead of Hoyoung");
                RecolourGlow = category.CreateEntry("RecolourGlow", true,
                    "Recolour the bow's glow from green to elven gold");
            }
            catch (Exception e)
            {
                LogError("Could not create the Enabled preference; leaving the game vanilla: " + Describe(e));
                _inert = true;
                return;
            }

            if (!Bindings.RunBootSelfCheck(LoggerInstance))
            {
                LogError("Boot self-check failed; leaving the game vanilla.");
                _inert = true;
                return;
            }

            string assetDirectory = Path.Combine(
                MelonEnvironment.GameRootDirectory, "UserData", "GuildrunLegolas");
            string meshPath = Path.Combine(assetDirectory, "legolas.grmesh");
            string bodyTexturePath = Path.Combine(assetDirectory, "legolas_body.rgba.gz");
            string weaponTexturePath = Path.Combine(assetDirectory, "legolas_weapon.rgba.gz");

            bool assetsPresent = true;
            assetsPresent &= CheckAsset(meshPath);
            assetsPresent &= CheckAsset(bodyTexturePath);
            assetsPresent &= CheckAsset(weaponTexturePath);
            if (!assetsPresent)
            {
                LogError("One or more player assets are missing; leaving the game vanilla.");
                _inert = true;
                return;
            }

            _skin = new Skin(meshPath, bodyTexturePath, weaponTexturePath);
            Log("Initialized. Waiting for EmberBalancing readiness to hold for 1.0 s.");
        }

        public override void OnUpdate()
        {
            // Heartbeat. Without it, "the mod's update loop is slow" and "the mod's update
            // loop never ran" produce the same evidence: a log that simply stops. One line
            // a second is free and turns a guess into a reading.
            _ticks++;
            float beat = Time.realtimeSinceStartup;
            // Only while waiting. Once the work has been attempted the interesting numbers
            // are the step timings, and a line a second for the rest of the session is log
            // spam in a file somebody has to read when something goes wrong.
            if (!_workAttempted && beat - _lastHeartbeat >= 1f)
            {
                _lastHeartbeat = beat;
                LoggerInstance.Msg(Prefix + "tick " + _ticks + " t=" + beat.ToString("0.0") +
                    "s inert=" + _inert + " attempted=" + _workAttempted +
                    " worstRead=" + _worstReadMs.ToString("0.0") + "ms");
            }

            if (_inert)
                return;
            if (_workAttempted)
            {
                // One texture per frame, deliberately NOT throttled with the readiness
                // poll below: each step is heavy on its own, so frames are the right
                // pacing, and the sooner the card art finishes the sooner the mod stops
                // costing anything at all.
                try { _skin?.StepCardArt(LoggerInstance); }
                catch (Exception e)
                {
                    LogError("Card art stepping failed safely: " + Describe(e));
                }
                ReportRenameWhenDue();
                return;
            }

            // ** READ THE FIELD, NEVER THE PROPERTY. EmberBalancing.Instance is
            //       public static IBalancing Instance => _instance ?? throw new ...
            // so before the game initialises balancing, every read THROWS. Reading it once
            // per frame meant an IL2CPP exception raised natively, unwound across the
            // interop boundary and rebuilt as a managed exception with a stack trace, 60
            // times a second on the main thread, for the whole 40-odd seconds before
            // balancing comes up. That is what made the game stop responding at the main
            // menu until Windows closed it as hung.
            //
            // _instance is exposed by the interop assembly as a plain
            // il2cpp_field_static_get_value -- a raw field read, no invoke, no exception,
            // ever. Same rule as the prefab backing fields elsewhere in this mod: when a
            // property can throw, read what it is wrapping.
            //
            // The try/catch stays as a guard, but it is no longer load-bearing.
            float now = Time.realtimeSinceStartup;
            if (now - _lastPoll < PollInterval)
                return;
            _lastPoll = now;

            bool ready = false;
            float readStartedAt = Time.realtimeSinceStartup;
            try
            {
                ready = Il2CppEmber.Balancing.EmberBalancing._instance != null;
            }
            catch
            {
                _readySince = -1f;
                return;
            }
            finally
            {
                // A readiness probe must not be able to cost more than the thing it guards.
                // If this ever gets slow again the log says so, with a number, instead of
                // the game simply stopping and everyone guessing.
                float readMs = (Time.realtimeSinceStartup - readStartedAt) * 1000f;
                if (readMs > _worstReadMs)
                {
                    _worstReadMs = readMs;
                    if (readMs > 25f)
                        LoggerInstance.Warning(Prefix + "readiness read took " +
                            readMs.ToString("0.0") + " ms");
                }
            }

            if (!ready)
            {
                _readySince = -1f;
                return;
            }

            if (_readySince < 0f)
            {
                _readySince = Time.realtimeSinceStartup;
                return;
            }

            if (Time.realtimeSinceStartup - _readySince < 1f)
                return;

            _workAttempted = true;
            try
            {
                bool enabled = _enabled != null && _enabled.Value;
                if (!enabled)
                {
                    Log("Enabled=false; leaving the game vanilla.");
                    return;
                }

                _skin.Apply(LoggerInstance);

                if (Read(RenameHero, true))
                {
                    try
                    {
                        NameOverride.Install(HarmonyInstance, LoggerInstance);
                        _renameInstalledAt = Time.realtimeSinceStartup;
                    }
                    catch (Exception e)
                    {
                        LoggerInstance.Warning(Prefix + "rename failed; the name stays " +
                            "vanilla and everything else is unaffected: " + Describe(e));
                    }
                }
                else
                {
                    Log("RenameHero=false; the hero stays named Hoyoung.");
                }

                // Flush the category to disk NOW, not at the next clean quit. MelonLoader
                // only writes preferences on an orderly shutdown, so a player who alt-F4s
                // would never get a file to edit and the per-feature switches would stay
                // invisible -- a line that is not in the file is not a switch.
                //
                // Deliberately here and NOT in OnInitializeMelon: MelonPreferences.Save()
                // writes the whole shared file, and mods load alphabetically, so this mod
                // initialises before the other Guildrun mods have created their categories.
                // Saving then would risk writing the file while their sections are not yet
                // registered. By this point the game has been running for seconds and every
                // mod is loaded, so the ordering question cannot arise.
                try { MelonPreferences.Save(); }
                catch (Exception e)
                {
                    LoggerInstance.Warning(Prefix + "could not write the preference file; the " +
                        "switches will appear after a normal quit instead: " + Describe(e));
                }
            }
            catch (Exception e)
            {
                LogError("Skin application failed safely; restoring the vanilla visual configuration: " +
                    Describe(e));
                try
                {
                    _skin?.Restore(LoggerInstance, "application failure");
                }
                catch (Exception restoreError)
                {
                    LogError("Unexpected top-level restore failure was contained: " + Describe(restoreError));
                }
            }
        }

        /// <summary>
        /// Says out loud whether the rename patch actually ran. calls=0 means the detour
        /// never executed (IL2CPP inlined the target); calls&gt;0 with swaps=0 means it ran
        /// and never saw the name, which is a completely different problem. Without this
        /// line both look identical from the outside: the hero is still called Hoyoung.
        /// </summary>
        private void ReportRenameWhenDue()
        {
            if (_renameReported || _renameInstalledAt < 0f)
                return;
            if (Time.realtimeSinceStartup - _renameInstalledAt < RenameReportDelay)
                return;
            _renameReported = true;
            try
            {
                Log("rename self-check: " + NameOverride.Stats + " -- " + NameOverride.Verdict);
            }
            catch (Exception)
            {
                // A diagnostic must never be the thing that breaks the mod.
            }
        }

        public override void OnDeinitializeMelon()
        {
            // The rename is a Harmony postfix on a process-global helper, so leaving it
            // armed after teardown leaks Legolas into whatever runs next. Disarm it FIRST
            // and unconditionally: it is a single flag and it must not depend on the skin
            // restore below succeeding.
            try { NameOverride.Disable(); }
            catch (Exception e)
            {
                LogError("Disarming the rename failed safely: " + Describe(e));
            }

            try
            {
                _skin?.Restore(LoggerInstance, "OnDeinitializeMelon");
            }
            catch (Exception e)
            {
                LogError("Unexpected top-level teardown failure was contained: " + Describe(e));
            }
            finally
            {
                _skin = null;
            }
        }

        private bool CheckAsset(string path)
        {
            try
            {
                if (File.Exists(path))
                    return true;
                LogError("Missing player asset: " + path);
                return false;
            }
            catch (Exception e)
            {
                LogError("Could not check player asset " + path + ": " + Describe(e));
                return false;
            }
        }

        internal void Log(string message)
        {
            LoggerInstance.Msg(Prefix + message);
        }

        internal void LogError(string message)
        {
            LoggerInstance.Error(Prefix + message);
        }

        /// <summary>Tolerant preference read: a preference that cannot be read must
        /// never take the mod down, it just falls back to the default.</summary>
        internal static bool Read(MelonPreferences_Entry<bool> entry, bool fallback)
        {
            try { return entry == null ? fallback : entry.Value; }
            catch (Exception) { return fallback; }
        }

        internal static string Describe(Exception e)
        {
            return e.ToString();
        }
    }
}
