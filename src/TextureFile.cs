using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace GuildrunLegolas
{
    /// <summary>
    /// Reads a .rgba.gz into a Texture2D.
    ///
    /// **** THIS FILE ONCE TOOK 18 SECONDS PER TEXTURE AND HUNG THE GAME. Measured, with a
    /// per-step timer, after three wrong diagnoses. The cause is one line of Il2CppInterop:
    ///
    ///     public override T this[int index] {
    ///         get => AsSpan()[index];
    ///         set => AsSpan()[index] = value;
    ///     }
    ///
    /// Every single element write to an Il2CppStructArray REBUILDS the Span over the native
    /// array. The old loop did that 4,194,304 times for one 2048x2048 texture, and fed it
    /// from four BinaryReader.ReadByte calls per pixel through a GZipStream on top. Four
    /// textures in the model swap meant over a minute of frozen main thread, so Windows
    /// declared the game unresponsive and closed it. The mod looked like it "crashed on
    /// start"; it was in here, counting to four million.
    ///
    /// -> THE RULE, and it is worth more than this fix: an interop collection's INDEXER is
    /// not a cheap operation, and a loop over one is not a loop over an array. Get the span
    /// ONCE (AsSpan is public, and it is a real System.Span in this managed assembly, not an
    /// Il2CppSystem.ReadOnlySpan, so the AOT GetPinnableReference trap does not apply here),
    /// or move the bytes in bulk. Never index an interop array per element at scale.
    ///
    /// -> And the second rule: this was invisible to every check that passed. It compiled
    /// clean, threw nothing, produced a byte-perfect texture, and was verified correct in
    /// play. Only a timer around the step found it. Cost is not correctness, and nothing
    /// that grades correctness will ever report it.
    /// </summary>
    internal static class TextureFile
    {
        internal static Texture2D Load(string path, string textureName)
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var gzip = new GZipStream(file, CompressionMode.Decompress, false);
            using var reader = new BinaryReader(gzip, Encoding.ASCII, false);

            RequireMagic(reader, "GRTX");
            Require(reader.ReadInt32() == 1, "Unsupported GRTX version.");
            int width = reader.ReadInt32();
            int height = reader.ReadInt32();
            Require(width > 0 && width <= 16384, "GRTX width is invalid: " + width + ".");
            Require(height > 0 && height <= 16384, "GRTX height is invalid: " + height + ".");
            int pixelCount = checked(width * height);
            int byteCount = checked(pixelCount * 4);

            // Bulk-read the pixels. BinaryReader does not read ahead -- each header call
            // consumes exactly its own bytes -- so the stream is positioned exactly at the
            // pixel data here and reading it straight through is safe.
            byte[] raw = new byte[byteCount];
            int filled = 0;
            while (filled < byteCount)
            {
                int n = reader.Read(raw, filled, byteCount - filled);
                if (n <= 0)
                    break;
                filled += n;
            }
            Require(filled == byteCount, "GRTX pixel data is short: expected " + byteCount +
                " bytes, got " + filled + ".");
            Require(reader.BaseStream.ReadByte() == -1, "GRTX contains unexpected trailing bytes.");

            var pixels = new Il2CppStructArray<Color32>(pixelCount);

            // ONE AsSpan for the whole texture. Everything below is ordinary managed memory.
            // Color32 is built explicitly rather than memcpy'd over the span, because that
            // stays correct whatever field order the generated interop struct happens to
            // have, and at this speed the difference does not matter.
            Span<Color32> span = pixels.AsSpan();
            for (int i = 0, o = 0; i < pixelCount; i++, o += 4)
                span[i] = new Color32(raw[o], raw[o + 1], raw[o + 2], raw[o + 3]);

            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = textureName
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            return texture;
        }

        private static void RequireMagic(BinaryReader reader, string expected)
        {
            byte[] bytes = reader.ReadBytes(expected.Length);
            Require(bytes.Length == expected.Length && Encoding.ASCII.GetString(bytes) == expected,
                "Invalid GRTX magic.");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
                throw new InvalidDataException(message);
        }
    }
}
