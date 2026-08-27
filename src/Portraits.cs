using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppEmber.Balancing.Sheets.Characters;
using MelonLoader;
using UnityEngine;

namespace GuildrunLegolas
{
    /// <summary>
    /// Replaces Hoyoung's 2D card art with the Legolas repaint.
    ///
    /// !! CharacterVisualConfig carries FIVE per-rank sprite arrays, not one, and an
    /// earlier version of this file filled exactly one of them:
    ///
    ///   PortraitSpritesPerRank          GetPortraitForRank         hero card
    ///   BreakoutPortraitSpritesPerRank  GetBreakoutPortraitForRank hero card
    ///   HalfBodyPortraitPerRank         GetHalfBodyPortraitForRank draft picker
    ///   FullPortraitSpritesPerRank      GetFullPortraitForRank     compendium, end screen
    ///   MediumPortraitSpritesPerRank    GetMediumPortraitForRank   hero portrait view
    ///
    /// HeroCardView reads the portrait and the breakout portrait on ADJACENT lines, so
    /// covering one and not the other drew Legolas over a Hoyoung frame-break layer on the
    /// same card, and the screen you draft on stayed pure Hoyoung. Note the odd name in the
    /// list: it is HalfBodyPortraitPerRank, with no "Sprites", unlike its four siblings.
    /// Each lambda below names its own backing field, so a field that moves in a future
    /// patch is a compile error rather than a slot that silently stays vanilla.
    ///
    /// The sprite metrics are NOT hardcoded. They come from portraits.json, generated from
    /// the game's own Sprite assets, because these rects and pivots are not the obvious
    /// values and a wrong one misplaces the art with no error at all: the main portrait's
    /// pivot is (0.4949, 0.1089), the round icon runs at 256 pixels per unit while its
    /// neighbour runs at 100, and the rank crops at 97.57027.
    ///
    /// !! USE Sprite.Create(texture, rect, pivot, ppu) -- the ORDINARY Unity order. This file
    /// previously used the texture-LAST overload, on a comment claiming the ordinary order
    /// "does not exist". Both halves were false: it exists, and the texture-last one forwards
    /// to CreateSpriteWithoutTextureScripting, which returns a valid non-null Sprite with no
    /// renderable texture. Every portrait drew blank while the log reported 23 of 23 replaced.
    ///
    /// Textures are shared by asset name: the four _Med slots are sub-rects of the Cropped
    /// textures, so 23 sprites ride on 19 textures and Medium costs no memory at all.
    /// </summary>
    internal sealed class Portraits
    {
        private sealed class Entry
        {
            public string sprite { get; set; }
            public string asset { get; set; }
            public string property { get; set; }
            public int rankIndex { get; set; }
            public float x { get; set; }
            public float y { get; set; }
            public float w { get; set; }
            public float h { get; set; }
            public float pivotX { get; set; }
            public float pivotY { get; set; }
            public float ppu { get; set; }
        }

        /// <summary>One of the five per-rank sprite arrays, with its own accessors.</summary>
        private sealed class RankArray
        {
            internal RankArray(string property,
                Func<CharacterVisualConfig, Il2CppReferenceArray<Sprite>> get,
                Action<CharacterVisualConfig, Il2CppReferenceArray<Sprite>> set)
            {
                Property = property;
                Get = get;
                Set = set;
            }

            internal readonly string Property;
            internal readonly Func<CharacterVisualConfig, Il2CppReferenceArray<Sprite>> Get;
            internal readonly Action<CharacterVisualConfig, Il2CppReferenceArray<Sprite>> Set;
            internal Il2CppReferenceArray<Sprite> Live;
            internal Sprite[] Snapshot;
            internal int Replaced;
            internal string Note;
        }

        /// <summary>All the sprite slots cut from ONE texture file, done in one step.</summary>
        private sealed class Group
        {
            internal string Asset;
            internal readonly List<Entry> Entries = new List<Entry>();
        }

        private readonly string _dir;
        private readonly List<Texture2D> _textures = new List<Texture2D>();
        private readonly List<Sprite> _sprites = new List<Sprite>();
        private readonly Dictionary<string, Texture2D> _textureByAsset =
            new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private RankArray[] _arrays;

        private Sprite _snapPortrait, _snapSquare, _snapSmall;
        private bool _singlesSnapped;
        private bool _applied;

        // Incremental load state. The 19 textures total about 230 MB once decompressed and
        // uploaded, and doing that in a single frame blocks the main thread long enough for
        // Windows to declare the game hung and close it -- the 5 s AppHang threshold is not
        // far above the cost of this work. One texture per call keeps every frame short.
        private CharacterVisualConfig _visual;
        private List<Group> _groups;
        private int _cursor;
        private int _replacedCount, _skippedCount;
        private int _slotCount;
        private float _slowestStepMs;
        private readonly List<string> _missingAssets = new List<string>();

        internal Portraits(string assetDirectory)
        {
            _dir = assetDirectory;
        }

        private static RankArray[] BuildArrays()
        {
            return new[]
            {
                new RankArray("PortraitSpritesPerRank",
                    v => v._PortraitSpritesPerRank_k__BackingField,
                    (v, a) => v._PortraitSpritesPerRank_k__BackingField = a),
                new RankArray("MediumPortraitSpritesPerRank",
                    v => v._MediumPortraitSpritesPerRank_k__BackingField,
                    (v, a) => v._MediumPortraitSpritesPerRank_k__BackingField = a),
                new RankArray("BreakoutPortraitSpritesPerRank",
                    v => v._BreakoutPortraitSpritesPerRank_k__BackingField,
                    (v, a) => v._BreakoutPortraitSpritesPerRank_k__BackingField = a),
                new RankArray("HalfBodyPortraitPerRank",
                    v => v._HalfBodyPortraitPerRank_k__BackingField,
                    (v, a) => v._HalfBodyPortraitPerRank_k__BackingField = a),
                new RankArray("FullPortraitSpritesPerRank",
                    v => v._FullPortraitSpritesPerRank_k__BackingField,
                    (v, a) => v._FullPortraitSpritesPerRank_k__BackingField = a),
            };
        }

        /// <summary>
        /// Snapshot everything and queue the work. Returns true if Step must now be called
        /// until it reports done. Nothing is loaded here: the snapshot must be complete
        /// before the first sprite is swapped, but the textures must not be.
        /// </summary>
        internal bool Begin(CharacterVisualConfig visual, MelonLogger.Instance logger)
        {
            string manifest = Path.Combine(_dir, "portraits.json");
            if (!File.Exists(manifest))
            {
                logger.Msg(Mod.Prefix + "portraits.json absent; card art stays vanilla");
                return false;
            }

            Entry[] entries;
            try
            {
                entries = JsonSerializer.Deserialize<Entry[]>(File.ReadAllText(manifest));
            }
            catch (Exception e)
            {
                logger.Warning(Mod.Prefix + "portraits.json unreadable; card art stays vanilla: " + e.Message);
                return false;
            }
            if (entries == null || entries.Length == 0)
                return false;

            _snapPortrait = visual.PortraitSprite;
            _snapSquare = visual.SquarePortraitSprite;
            _snapSmall = visual.SmallPortraitSprite;
            _singlesSnapped = true;

            _arrays = BuildArrays();
            foreach (RankArray array in _arrays)
            {
                try
                {
                    array.Live = array.Get(visual);
                }
                catch (Exception e)
                {
                    array.Note = "unreadable (" + e.GetType().Name + ")";
                    continue;
                }
                if (array.Live == null)
                {
                    // The game leaves this array empty for this hero, so nothing draws
                    // from it. Do NOT invent one: creating an array where the game had
                    // none would make the UI render a layer it deliberately omits.
                    array.Note = "null in game, left alone";
                    continue;
                }
                array.Snapshot = new Sprite[array.Live.Length];
                for (int i = 0; i < array.Snapshot.Length; i++)
                    array.Snapshot[i] = array.Live[i];
            }

            // Group the slots by texture FILE so each step loads exactly one texture. The
            // manifest is ordered by property, not by asset, so this regroups it.
            _visual = visual;
            _slotCount = entries.Length;
            _groups = new List<Group>();
            var byAsset = new Dictionary<string, Group>(StringComparer.OrdinalIgnoreCase);
            foreach (Entry e in entries)
            {
                string asset = e.asset ?? string.Empty;
                Group group;
                if (!byAsset.TryGetValue(asset, out group))
                {
                    group = new Group { Asset = asset };
                    byAsset[asset] = group;
                    _groups.Add(group);
                }
                group.Entries.Add(e);
            }
            _cursor = 0;
            return true;
        }

        /// <summary>
        /// Load ONE texture and fill every slot cut from it. Returns true when there is no
        /// work left. Called from OnUpdate rather than a coroutine, because the mod already
        /// owns an update loop and MelonCoroutines is not Unity's scheduler.
        /// </summary>
        internal bool Step(MelonLogger.Instance logger)
        {
            if (_groups == null)
                return true;
            if (_cursor >= _groups.Count)
            {
                Finish(logger);
                return true;
            }

            float startedAt = Time.realtimeSinceStartup;
            Group group = _groups[_cursor++];
            foreach (Entry e in group.Entries)
            {
                Texture2D tex = LoadShared(e, logger, _missingAssets);
                if (tex == null)
                {
                    _skippedCount++;
                    continue;
                }

                // **** TEXTURE FIRST. The ordinary Unity argument order, and this is the whole
                // reason every portrait rendered BLANK. A previous version called
                //     Sprite.Create(rect, pivot, ppu, texture)
                // with a comment claiming the texture-last order was the only one generated.
                // Both claims were false. That overload exists AND the normal one exists, and
                // the texture-last one is:
                //     public static Sprite Create(Rect rect, Vector2 pivot, float ppu, Texture2D texture)
                //         => CreateSpriteWithoutTextureScripting(rect, pivot, ppu, texture);
                // "WithoutTextureScripting" is Unity's editor path that builds a sprite with no
                // renderable texture binding. It returns a perfectly valid, non-null Sprite, so
                // every guard passed and the log honestly reported 23 of 23 replaced -- while
                // the game drew nothing at all.
                Sprite sprite = Sprite.Create(tex, new Rect(e.x, e.y, e.w, e.h),
                    new Vector2(e.pivotX, e.pivotY), e.ppu);
                if (sprite == null)
                {
                    _skippedCount++;
                    continue;
                }
                // Read the texture BACK off the finished sprite. A sprite that is non-null but
                // textureless is exactly the failure above, and it is invisible to every other
                // check: it is the difference between "we made 23 sprites" and "the player can
                // see 23 sprites". Never count a slot that cannot draw.
                if (sprite.texture == null)
                {
                    logger.Warning(Mod.Prefix + "sprite '" + e.sprite + "' came back with no " +
                        "texture bound and would render blank; skipping it");
                    try { UnityEngine.Object.Destroy(sprite); } catch (Exception) { }
                    _skippedCount++;
                    continue;
                }
                sprite.name = "Legolas_" + e.sprite;
                _sprites.Add(sprite);

                if (Assign(_visual, e, sprite))
                    _replacedCount++;
                else
                    _skippedCount++;
            }

            float ms = (Time.realtimeSinceStartup - startedAt) * 1000f;
            if (ms > _slowestStepMs)
                _slowestStepMs = ms;

            if (_cursor >= _groups.Count)
            {
                Finish(logger);
                return true;
            }
            return false;
        }

        private void Finish(MelonLogger.Instance logger)
        {
            _groups = null;

            foreach (RankArray array in _arrays)
            {
                if (array.Live == null || array.Replaced == 0)
                    continue;
                try { array.Set(_visual, array.Live); }
                catch (Exception e)
                {
                    logger.Warning(Mod.Prefix + "card art: could not write back " +
                        array.Property + ": " + e.Message);
                }
            }

            _applied = _replacedCount > 0;

            // Report per array, because "the card art is wrong" and "that array does not
            // exist on this hero" look identical from the outside. This is also the only
            // place that answers, from a real run, which arrays the game actually fills.
            var report = new StringBuilder();
            report.Append(Mod.Prefix).Append("card art: ").Append(_replacedCount)
                .Append(" of ").Append(_slotCount).Append(" sprite slot(s) replaced on ")
                .Append(_textures.Count).Append(" texture(s)");
            if (_skippedCount > 0)
                report.Append(", ").Append(_skippedCount).Append(" skipped");
            report.AppendLine();
            // The slowest single frame is the number that matters: Windows closes a window
            // that stops answering for 5 s, and loading all of this at once is what put the
            // mod near that line in the first place. If this ever creeps up, it is the
            // warning, not a crash report.
            report.Append("  slowest single step: ")
                .Append(_slowestStepMs.ToString("0")).Append(" ms");
            report.AppendLine();
            report.Append("  PortraitSprite/SquarePortraitSprite/SmallPortraitSprite: set");
            foreach (RankArray array in _arrays)
            {
                report.AppendLine();
                report.Append("  ").Append(array.Property).Append(": ");
                if (array.Note != null)
                    report.Append(array.Note);
                else
                    report.Append(array.Replaced).Append('/').Append(array.Live.Length)
                        .Append(" slot(s) replaced");
            }
            if (_missingAssets.Count > 0)
            {
                report.AppendLine();
                report.Append("  missing asset file(s): ")
                    .Append(string.Join(", ", _missingAssets));
            }
            logger.Msg(report.ToString());
        }

        /// <summary>
        /// One Texture2D per asset FILE, not per sprite. Several sprites legitimately name
        /// the same file -- the four _Med slots are sub-rects of the Cropped textures -- and
        /// loading a 16 MB texture once per sprite that references it would multiply the
        /// mod's memory for no visual gain.
        /// </summary>
        private Texture2D LoadShared(Entry e, MelonLogger.Instance logger, List<string> missing)
        {
            string asset = e.asset ?? string.Empty;
            Texture2D cached;
            if (_textureByAsset.TryGetValue(asset, out cached))
                return cached;

            string path = Path.Combine(_dir, asset);
            if (!File.Exists(path))
            {
                if (!missing.Contains(asset))
                    missing.Add(asset);
                _textureByAsset[asset] = null;
                return null;
            }
            try
            {
                Texture2D tex = TextureFile.Load(path, "GuildrunLegolas." + asset);
                _textures.Add(tex);
                _textureByAsset[asset] = tex;
                return tex;
            }
            catch (Exception ex)
            {
                logger.Warning(Mod.Prefix + "portrait texture '" + asset +
                    "' failed to load: " + ex.Message);
                _textureByAsset[asset] = null;
                return null;
            }
        }

        private bool Assign(CharacterVisualConfig visual, Entry e, Sprite sprite)
        {
            switch (e.property)
            {
                case "PortraitSprite":
                    visual.PortraitSprite = sprite;
                    return true;
                case "SquarePortraitSprite":
                    visual.SquarePortraitSprite = sprite;
                    return true;
                case "SmallPortraitSprite":
                    visual.SmallPortraitSprite = sprite;
                    return true;
            }

            for (int i = 0; i < _arrays.Length; i++)
            {
                RankArray array = _arrays[i];
                if (!string.Equals(array.Property, e.property, StringComparison.Ordinal))
                    continue;
                if (array.Live == null)
                    return false;
                if (e.rankIndex < 0 || e.rankIndex >= array.Live.Length)
                    return false;
                array.Live[e.rankIndex] = sprite;
                array.Replaced++;
                return true;
            }
            return false;
        }

        internal void Restore(CharacterVisualConfig visual, MelonLogger.Instance logger)
        {
            if (!_applied && _textures.Count == 0 && !_singlesSnapped)
                return;
            try
            {
                if (visual != null)
                {
                    if (_singlesSnapped)
                    {
                        try { visual.PortraitSprite = _snapPortrait; } catch (Exception) { }
                        try { visual.SquarePortraitSprite = _snapSquare; } catch (Exception) { }
                        try { visual.SmallPortraitSprite = _snapSmall; } catch (Exception) { }
                    }
                    if (_arrays != null)
                    {
                        foreach (RankArray array in _arrays)
                        {
                            if (array.Live == null || array.Snapshot == null)
                                continue;
                            int count = Math.Min(array.Live.Length, array.Snapshot.Length);
                            for (int i = 0; i < count; i++)
                            {
                                try { array.Live[i] = array.Snapshot[i]; }
                                catch (Exception) { }
                            }
                            try { array.Set(visual, array.Live); } catch (Exception) { }
                        }
                    }
                }
                for (int i = 0; i < _sprites.Count; i++)
                {
                    try { if (_sprites[i] != null) UnityEngine.Object.Destroy(_sprites[i]); }
                    catch (Exception) { }
                }
                for (int i = 0; i < _textures.Count; i++)
                {
                    try { if (_textures[i] != null) UnityEngine.Object.Destroy(_textures[i]); }
                    catch (Exception) { }
                }
            }
            finally
            {
                _sprites.Clear();
                _textures.Clear();
                _textureByAsset.Clear();
                _missingAssets.Clear();
                _arrays = null;
                _groups = null;
                _visual = null;
                _cursor = 0;
                _replacedCount = 0;
                _skippedCount = 0;
                _slotCount = 0;
                _slowestStepMs = 0f;
                _snapPortrait = null;
                _snapSquare = null;
                _snapSmall = null;
                _singlesSnapped = false;
                _applied = false;
            }
        }
    }
}
