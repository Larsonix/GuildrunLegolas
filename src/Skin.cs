using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppEmber.Balancing.Sheets.Characters;
using Il2Cppgg.leyline.balancing.Sheets;
using MelonLoader;
using UnityEngine;

using Il2CppArray = Il2CppSystem.Array;
using Il2CppBindingFlags = Il2CppSystem.Reflection.BindingFlags;
using Il2CppFieldInfo = Il2CppSystem.Reflection.FieldInfo;
using Il2CppObject = Il2CppSystem.Object;
using RType = Il2CppSystem.Type;

namespace GuildrunLegolas
{
    internal sealed class Skin
    {
        private const string HoyoungTitle = "Hoyoung";
        private const string BodyMeshName = "body_geo";
        private const Il2CppBindingFlags Declared =
            Il2CppBindingFlags.Instance | Il2CppBindingFlags.Public |
            Il2CppBindingFlags.NonPublic | Il2CppBindingFlags.DeclaredOnly;

        private readonly string _meshPath;
        private readonly string _bodyTexturePath;
        private readonly string _weaponTexturePath;

        private CharacterVisualConfig _visual;
        private GameObject _snapshotPrefab;
        private Il2CppReferenceArray<GameObject> _snapshotRankArray;
        private GameObject[] _snapshotRankValues;
        private bool _snapshotTaken;
        private bool _applied;

        private GameObject _holder;
        private GameObject _clone;
        private Mesh _mesh;
        private Mesh _bakedMesh;
        private Texture2D _bodyTexture;
        private Texture2D _weaponTexture;
        private Texture2D _bodyEmissive;
        private Texture2D _weaponEmissive;
        private readonly List<Material> _materials = new List<Material>();
        private Portraits _portraits;

        internal Skin(string meshPath, string bodyTexturePath, string weaponTexturePath)
        {
            _meshPath = meshPath;
            _bodyTexturePath = bodyTexturePath;
            _weaponTexturePath = weaponTexturePath;
        }

        // Step timing. Every step logs the instant it COMPLETES, so if the mod stops the
        // log names the last step that finished and therefore the one that is stuck. A
        // total printed at the end is useless for a run that never reaches the end.
        private float _stepStartedAt;
        private MelonLogger.Instance _stepLogger;

        private void StepBegin(MelonLogger.Instance logger)
        {
            _stepLogger = logger;
            _stepStartedAt = Time.realtimeSinceStartup;
        }

        private void StepDone(string what)
        {
            float ms = (Time.realtimeSinceStartup - _stepStartedAt) * 1000f;
            if (_stepLogger != null)
                _stepLogger.Msg(Mod.Prefix + "step " + what + ": " + ms.ToString("0") + " ms");
            _stepStartedAt = Time.realtimeSinceStartup;
        }

        internal void Apply(MelonLogger.Instance logger)
        {
            StepBegin(logger);
            _visual = FindHoyoungVisual();
            StepDone("FindHoyoungVisual");
            if (_visual == null)
                throw new InvalidOperationException("Could not find the CharacterEntry titled Hoyoung.");

            // Snapshot unconditionally, before any feature gate. Restore has to be able to
            // put back whatever was touched, and deciding what to remember based on which
            // switches happen to be on today is how a revert quietly stops covering a case.
            Snapshot();

            if (Mod.Read(Mod.ReplaceModel, true))
            {
                ApplyModel(logger);
            }
            else
            {
                logger.Msg(Mod.Prefix + "ReplaceModel=false; the 3D board model stays vanilla");
            }

            // Card art. Isolated from the mesh swap: if it fails the model still ships.
            // Only QUEUED here -- the textures are loaded a few per second by StepCardArt,
            // because loading all 19 in this one frame is what put the mod within reach of
            // the 5 s window after which Windows closes an unresponsive game.
            try
            {
                if (Mod.Read(Mod.ReplaceCardArt, true))
                {
                    _portraits = new Portraits(System.IO.Path.GetDirectoryName(_meshPath));
                    CardArtPending = _portraits.Begin(_visual, logger);
                }
                else
                {
                    logger.Msg(Mod.Prefix + "ReplaceCardArt=false; card art stays vanilla");
                }
            }
            catch (Exception e)
            {
                CardArtPending = false;
                logger.Warning(Mod.Prefix + "card art failed; the model is unaffected: " + e.Message);
            }
        }

        /// <summary>True while card art still has textures left to load.</summary>
        internal bool CardArtPending { get; private set; }

        /// <summary>
        /// Load the next card art texture. One call per frame. A failure here must never
        /// touch the model, which is already applied and verified by this point.
        /// </summary>
        internal void StepCardArt(MelonLogger.Instance logger)
        {
            if (!CardArtPending)
                return;
            try
            {
                if (_portraits == null || _portraits.Step(logger))
                    CardArtPending = false;
            }
            catch (Exception e)
            {
                CardArtPending = false;
                logger.Warning(Mod.Prefix + "card art stopped partway; the model is " +
                    "unaffected and whatever loaded stays: " + e.Message);
            }
        }

        /// <summary>
        /// The 3D board model: clone the prefab, swap the mesh and the materials, repoint
        /// the visual config. Gated by ReplaceModel, which is the switch a player reaches
        /// for first, because the model is the piece most likely to be wrong on a build
        /// this mod has not seen.
        /// </summary>
        private void ApplyModel(MelonLogger.Instance logger)
        {
            if (_snapshotPrefab == null)
                throw new InvalidOperationException("Hoyoung's visual Prefab backing field is null.");

            _holder = new GameObject("GuildrunLegolas.InactiveHolder");
            _holder.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(_holder);
            _clone = UnityEngine.Object.Instantiate(_snapshotPrefab, _holder.transform).TryCast<GameObject>();
            if (_clone == null)
                throw new InvalidOperationException("Instantiating Hoyoung's prefab returned null.");
            _clone.SetActive(false);
            if (_clone.activeSelf || _clone.activeInHierarchy)
                throw new InvalidOperationException("The Hoyoung clone unexpectedly became active.");
            StepDone("Instantiate clone");

            SkinnedMeshRenderer bodyRenderer = FindBodyRenderer(_clone);
            if (bodyRenderer == null)
                throw new InvalidOperationException("No SkinnedMeshRenderer with sharedMesh.name body_geo was found.");
            StepDone("FindBodyRenderer");

            _mesh = MeshFile.Load(_meshPath);
            StepDone("MeshFile.Load");
            _bodyTexture = TextureFile.Load(_bodyTexturePath, "GuildrunLegolas.Body");
            StepDone("TextureFile.Load body");
            _weaponTexture = TextureFile.Load(_weaponTexturePath, "GuildrunLegolas.Weapon");
            StepDone("TextureFile.Load weapon");
            if (Mod.Read(Mod.RecolourGlow, true))
            {
                string dir = System.IO.Path.GetDirectoryName(_meshPath);
                _bodyEmissive = LoadOptional(System.IO.Path.Combine(dir, "legolas_body_em.rgba.gz"),
                    "GuildrunLegolas.BodyEmissive");
                _weaponEmissive = LoadOptional(System.IO.Path.Combine(dir, "legolas_weapon_em.rgba.gz"),
                    "GuildrunLegolas.WeaponEmissive");
            }
            StepDone("emissive load");
            bodyRenderer.sharedMesh = _mesh;
            StepDone("assign sharedMesh");

            ReplaceMaterials(_clone);
            StepDone("ReplaceMaterials");

            _visual._Prefab_k__BackingField = _clone;
            if (_snapshotRankArray != null)
            {
                for (int i = 0; i < _snapshotRankValues.Length; i++)
                {
                    if (_snapshotRankValues[i] != null)
                        _snapshotRankArray[i] = _clone;
                }
                _visual._PrefabsPerRank_k__BackingField = _snapshotRankArray;
            }
            _applied = true;
            StepDone("repoint prefab slots");

            Verify(bodyRenderer, logger);
            StepDone("Verify (incl. BakeMesh)");
            logger.Msg(Mod.Prefix + "Legolas skin applied to Hoyoung's prefab and all non-null rank slots.");
        }

        internal void Restore(MelonLogger.Instance logger, string reason)
        {
            if (!_snapshotTaken && _holder == null && _mesh == null && _materials.Count == 0)
                return;

            bool ok = true;
            try
            {
                if (_snapshotTaken && _visual != null)
                {
                    try
                    {
                        _visual._Prefab_k__BackingField = _snapshotPrefab;
                    }
                    catch (Exception e)
                    {
                        ok = false;
                        LogRestoreError(logger, "Prefab", e);
                    }

                    if (_snapshotRankArray != null && _snapshotRankValues != null)
                    {
                        int count = Math.Min(_snapshotRankArray.Length, _snapshotRankValues.Length);
                        for (int i = 0; i < count; i++)
                        {
                            try { _snapshotRankArray[i] = _snapshotRankValues[i]; }
                            catch (Exception e)
                            {
                                ok = false;
                                LogRestoreError(logger, "rank slot " + i, e);
                            }
                        }
                        try
                        {
                            _visual._PrefabsPerRank_k__BackingField = _snapshotRankArray;
                        }
                        catch (Exception e)
                        {
                            ok = false;
                            LogRestoreError(logger, "rank array field", e);
                        }
                    }
                }

                try
                {
                    if (IsLive(_holder))
                        UnityEngine.Object.Destroy(_holder);
                }
                catch (Exception e)
                {
                    ok = false;
                    LogRestoreError(logger, "inactive holder", e);
                }

                for (int i = 0; i < _materials.Count; i++)
                {
                    try { DestroyObject(_materials[i]); }
                    catch (Exception e)
                    {
                        ok = false;
                        LogRestoreError(logger, "material " + i, e);
                    }
                }

                try { if (_portraits != null) _portraits.Restore(_visual, logger); }
                catch (Exception e)
                {
                    ok = false;
                    LogRestoreError(logger, "card art", e);
                }
                try { DestroyObject(_bakedMesh); }
                catch (Exception e)
                {
                    ok = false;
                    LogRestoreError(logger, "baked verification mesh", e);
                }
                try { DestroyObject(_mesh); }
                catch (Exception e)
                {
                    ok = false;
                    LogRestoreError(logger, "Legolas mesh", e);
                }
                try { DestroyObject(_bodyTexture); }
                catch (Exception e)
                {
                    ok = false;
                    LogRestoreError(logger, "body texture", e);
                }
                try { DestroyObject(_bodyEmissive); } catch (Exception) { }
                try { DestroyObject(_weaponEmissive); } catch (Exception) { }
                try { DestroyObject(_weaponTexture); }
                catch (Exception e)
                {
                    ok = false;
                    LogRestoreError(logger, "weapon texture", e);
                }

                logger.Msg(Mod.Prefix + "Restore " + (ok ? "completed" : "completed with errors") +
                    "; reason=" + reason + "; wasApplied=" + _applied + ".");
            }
            finally
            {
                _applied = false;
                _snapshotTaken = false;
                _visual = null;
                _snapshotPrefab = null;
                _snapshotRankArray = null;
                _snapshotRankValues = null;
                _holder = null;
                _clone = null;
                _mesh = null;
                _bakedMesh = null;
                _bodyTexture = null;
                _weaponTexture = null;
                _bodyEmissive = null;
                _weaponEmissive = null;
                _materials.Clear();
            }
        }

        private void Snapshot()
        {
            _snapshotPrefab = _visual._Prefab_k__BackingField;
            _snapshotRankArray = _visual._PrefabsPerRank_k__BackingField;
            if (_snapshotRankArray != null)
            {
                _snapshotRankValues = new GameObject[_snapshotRankArray.Length];
                for (int i = 0; i < _snapshotRankValues.Length; i++)
                    _snapshotRankValues[i] = _snapshotRankArray[i];
            }
            else
            {
                _snapshotRankValues = null;
            }
            _snapshotTaken = true;
        }

        private static CharacterVisualConfig FindHoyoungVisual()
        {
            RType holderBase = Il2CppType.Of<BalancingSheetHolder>();
            Il2CppReferenceArray<UnityEngine.Object> holders =
                Resources.FindObjectsOfTypeAll(holderBase);
            int holderCount = holders == null ? 0 : holders.Length;
            for (int i = 0; i < holderCount; i++)
            {
                Il2CppObject holder;
                try { holder = holders[i]; }
                catch { continue; }
                if (holder == null)
                    continue;

                RType holderType = Il2CppTypeOf(holder);
                Il2CppFieldInfo entriesField = FindFieldInChain(holderType, "<Entries>k__BackingField");
                if (entriesField == null)
                    continue;

                Il2CppObject entriesObject;
                try { entriesObject = entriesField.GetValue(holder); }
                catch { continue; }
                if (entriesObject == null)
                    continue;

                Il2CppArray entries;
                try { entries = entriesObject.Cast<Il2CppArray>(); }
                catch { continue; }

                int count;
                try { count = entries.Length; }
                catch { continue; }
                for (int entryIndex = 0; entryIndex < count; entryIndex++)
                {
                    Il2CppObject entryObject;
                    try { entryObject = entries.GetValue(entryIndex); }
                    catch { continue; }
                    CharacterEntry character = entryObject?.TryCast<CharacterEntry>();
                    if (character == null)
                        continue;
                    try
                    {
                        if (string.Equals(character.Title, HoyoungTitle, StringComparison.Ordinal))
                            return character.VisualConfig;
                    }
                    catch { }
                }
            }
            return null;
        }

        private static SkinnedMeshRenderer FindBodyRenderer(GameObject clone)
        {
            Il2CppReferenceArray<Component> components =
                clone.GetComponentsInChildren(Il2CppType.Of<SkinnedMeshRenderer>(), true);
            int count = components == null ? 0 : components.Length;
            for (int i = 0; i < count; i++)
            {
                SkinnedMeshRenderer renderer = components[i]?.TryCast<SkinnedMeshRenderer>();
                if (renderer == null)
                    continue;
                try
                {
                    if (renderer.sharedMesh != null &&
                        string.Equals(renderer.sharedMesh.name, BodyMeshName, StringComparison.Ordinal))
                        return renderer;
                }
                catch { }
            }
            return null;
        }

        private void ReplaceMaterials(GameObject clone)
        {
            Il2CppReferenceArray<Component> components =
                clone.GetComponentsInChildren(Il2CppType.Of<Renderer>(), true);
            int rendererCount = components == null ? 0 : components.Length;
            for (int i = 0; i < rendererCount; i++)
            {
                Renderer renderer = components[i]?.TryCast<Renderer>();
                if (renderer == null)
                    continue;

                Il2CppReferenceArray<Material> existing = renderer.sharedMaterials;
                if (existing == null)
                    continue;
                var replacements = new Il2CppReferenceArray<Material>(existing.Length);
                for (int slot = 0; slot < existing.Length; slot++)
                {
                    Material original = existing[slot];
                    if (original == null)
                    {
                        replacements[slot] = null;
                        continue;
                    }

                    var material = new Material(original);
                    _materials.Add(material);
                    string originalName = original.name ?? string.Empty;
                    if (originalName.StartsWith("Hoyoung_Weapon_Mat", StringComparison.Ordinal))
                    {
                        SetColorTexture(material, _weaponTexture);
                        SetEmissive(material, _weaponEmissive);
                    }
                    else if (originalName.StartsWith("Hoyoung_Mat", StringComparison.Ordinal))
                    {
                        SetColorTexture(material, _bodyTexture);
                        SetEmissive(material, _bodyEmissive);
                    }
                    replacements[slot] = material;
                }
                renderer.sharedMaterials = replacements;
            }
        }

        private static void SetColorTexture(Material material, Texture2D texture)
        {
            string[] properties = { "_BaseColorMap", "_BaseMap", "_MainTex" };
            for (int i = 0; i < properties.Length; i++)
            {
                if (material.HasProperty(properties[i]))
                    material.SetTexture(properties[i], texture);
            }
        }

        /// <summary>Optional asset: a missing emissive map is skipped, never fatal.</summary>
        private static Texture2D LoadOptional(string path, string name)
        {
            try { return System.IO.File.Exists(path) ? TextureFile.Load(path, name) : null; }
            catch (Exception) { return null; }
        }

        /// <summary>
        /// Setting the MAP alone is not enough, and this was MEASURED rather than guessed:
        /// flooding the colour atlas with solid magenta turned the bow magenta but left its
        /// edges glowing GREEN, which proves the glow is emission -- and it stayed green
        /// with our gold map bound, because lilToon multiplies the emission map by
        /// _EmissionColor and that tint is still the original green. Neutralising the tint
        /// to white lets the map's own colour through.
        /// </summary>
        private static void SetEmissive(Material material, Texture2D texture)
        {
            if (texture == null || material == null)
                return;
            try
            {
                if (material.HasProperty("_EmissionMap"))
                    material.SetTexture("_EmissionMap", texture);
                if (material.HasProperty("_EmissionColor"))
                    material.SetColor("_EmissionColor", Color.white);
            }
            catch (Exception)
            {
                // Cosmetic only. A shader that refuses these keeps its original glow.
            }
        }

        private void Verify(SkinnedMeshRenderer bodyRenderer, MelonLogger.Instance logger)
        {
            if (!IsLive(bodyRenderer))
                throw new InvalidOperationException("The body renderer is no longer live during verification.");

            Il2CppReferenceArray<Transform> bones = bodyRenderer.bones;
            Il2CppStructArray<Matrix4x4> bindposes = _mesh.bindposes;
            int boneCount = bones == null ? 0 : bones.Length;
            int bindposeCount = bindposes == null ? 0 : bindposes.Length;
            string rootName = bodyRenderer.rootBone == null ? "<null>" : bodyRenderer.rootBone.name;
            if (boneCount != bindposeCount)
                throw new InvalidOperationException("Bone count " + boneCount +
                    " does not match bindpose count " + bindposeCount + ".");
            if (boneCount != 109)
                throw new InvalidOperationException("Bone and bindpose count was " + boneCount + ", expected 109.");

            _bakedMesh = new Mesh { name = "GuildrunLegolas.BakedVerification" };
            bodyRenderer.BakeMesh(_bakedMesh);
            Vector3 bakedSize = _bakedMesh.bounds.size;

            // ASSERT the baked size, do not merely log it. This is the cheapest catch for
            // the worst failure this mod can have: a transposed bindpose or a mismatched
            // bone order still skins "successfully" and still logs a number, but collapses
            // every vertex onto the origin (size near zero) or flings them apart (size in
            // the thousands). Logging a figure nobody compares is not an instrument.
            // Hoyoung measures about 1.2 x 2.95 x 0.8 in bind pose, the tall axis being the
            // bow, so anything outside this band means the skinning is wrong.
            float bakedMagnitude = bakedSize.magnitude;
            if (!(bakedMagnitude > 0.5f) || bakedMagnitude > 20f)
                throw new InvalidOperationException(
                    "Baked bounds magnitude " + bakedMagnitude.ToString("0.###") +
                    " is outside the expected 0.5 to 20 range, so the skinning is wrong " +
                    "(a transposed bindpose or a mismatched bone order). Size=" +
                    VectorText(bakedSize));

            var report = new StringBuilder();
            report.AppendLine(Mod.Prefix + "verification");
            report.AppendLine("  mesh.name=" + _mesh.name);
            report.AppendLine("  mesh.vertexCount=" + _mesh.vertexCount);
            report.AppendLine("  mesh.bindposes.Length=" + bindposeCount);
            report.AppendLine("  mesh.subMeshCount=" + _mesh.subMeshCount);
            report.AppendLine("  smr.bones.Length=" + boneCount);
            report.AppendLine("  smr.rootBone.name=" + rootName);
            report.AppendLine("  baked.bounds.size=" + VectorText(bakedSize));

            Il2CppReferenceArray<Component> components =
                _clone.GetComponentsInChildren(Il2CppType.Of<Renderer>(), true);
            int rendererCount = components == null ? 0 : components.Length;
            for (int i = 0; i < rendererCount; i++)
            {
                Renderer renderer = components[i]?.TryCast<Renderer>();
                if (renderer == null)
                    continue;
                Il2CppReferenceArray<Material> materials = renderer.sharedMaterials;
                int materialCount = materials == null ? 0 : materials.Length;
                for (int slot = 0; slot < materialCount; slot++)
                {
                    Material material = materials[slot];
                    string shaderName = material == null || material.shader == null
                        ? "<null>"
                        : material.shader.name;
                    report.Append("  renderer[").Append(i).Append("].material[")
                        .Append(slot).Append("].shader.name=").AppendLine(shaderName);
                }
            }
            logger.Msg(report.ToString());
        }

        private static string VectorText(Vector3 value)
        {
            return value.x.ToString("0.###", CultureInfo.InvariantCulture) + "," +
                value.y.ToString("0.###", CultureInfo.InvariantCulture) + "," +
                value.z.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static void LogRestoreError(MelonLogger.Instance logger, string step, Exception e)
        {
            logger.Error(Mod.Prefix + "Restore " + step + " failed safely: " + Mod.Describe(e));
        }

        private static void DestroyObject(UnityEngine.Object value)
        {
            if (value != null)
                UnityEngine.Object.Destroy(value);
        }

        private static bool IsLive(GameObject value)
        {
            if (value == null)
                return false;
            try { return value.scene.IsValid(); }
            catch { return false; }
        }

        private static bool IsLive(Component value)
        {
            if (value == null)
                return false;
            try { return value.gameObject != null && value.gameObject.scene.IsValid(); }
            catch { return false; }
        }

        private static Il2CppFieldInfo FindFieldInChain(RType type, string name)
        {
            for (RType current = type; current != null; current = SafeBase(current))
            {
                string fullName;
                try { fullName = current.FullName ?? string.Empty; }
                catch { continue; }
                if (fullName == "System.Object" || fullName == "Il2CppSystem.Object")
                    break;

                Il2CppFieldInfo field;
                try { field = current.GetField(name, Declared); }
                catch { field = null; }
                if (field != null)
                    return field;
            }
            return null;
        }

        private static RType SafeBase(RType type)
        {
            try { return type.BaseType; }
            catch { return null; }
        }

        private static RType Il2CppTypeOf(Il2CppObject value)
        {
            if (value == null)
                return null;
            try
            {
                IntPtr pointer = value.Pointer;
                if (pointer == IntPtr.Zero) return null;
                IntPtr klass = IL2CPP.il2cpp_object_get_class(pointer);
                if (klass == IntPtr.Zero) return null;
                IntPtr type = IL2CPP.il2cpp_class_get_type(klass);
                if (type == IntPtr.Zero) return null;
                IntPtr typeObject = IL2CPP.il2cpp_type_get_object(type);
                return typeObject == IntPtr.Zero ? null : new RType(typeObject);
            }
            catch
            {
                return null;
            }
        }
    }
}
