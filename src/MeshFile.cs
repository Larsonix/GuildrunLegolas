using System;
using System.IO;
using System.Text;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace GuildrunLegolas
{
    internal static class MeshFile
    {
        private const int ExpectedVertexCount = 7281;
        private const int ExpectedBoneCount = 109;
        private const int ExpectedSubmeshCount = 2;

        internal static Mesh Load(string path)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            using var reader = new BinaryReader(stream, Encoding.ASCII, false);

            RequireMagic(reader, "GRLM");
            Require(reader.ReadInt32() == 1, "Unsupported GRLM version.");

            int vertexCount = reader.ReadInt32();
            int boneCount = reader.ReadInt32();
            int submeshCount = reader.ReadInt32();
            Require(vertexCount == ExpectedVertexCount,
                "GRLM vertex count was " + vertexCount + ", expected " + ExpectedVertexCount + ".");
            Require(boneCount == ExpectedBoneCount,
                "GRLM bone count was " + boneCount + ", expected " + ExpectedBoneCount + ".");
            Require(submeshCount == ExpectedSubmeshCount,
                "GRLM submesh count was " + submeshCount + ", expected " + ExpectedSubmeshCount + ".");

            var positions = new Il2CppStructArray<Vector3>(vertexCount);
            for (int i = 0; i < vertexCount; i++)
                positions[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

            var normals = new Il2CppStructArray<Vector3>(vertexCount);
            for (int i = 0; i < vertexCount; i++)
                normals[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

            var uv = new Il2CppStructArray<Vector2>(vertexCount);
            for (int i = 0; i < vertexCount; i++)
                uv[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());

            var weights = new Il2CppStructArray<BoneWeight>(vertexCount);
            for (int i = 0; i < vertexCount; i++)
            {
                BoneWeight weight = default;
                weight.weight0 = reader.ReadSingle();
                weight.weight1 = reader.ReadSingle();
                weight.weight2 = reader.ReadSingle();
                weight.weight3 = reader.ReadSingle();
                weights[i] = weight;
            }

            for (int i = 0; i < vertexCount; i++)
            {
                BoneWeight weight = weights[i];
                weight.boneIndex0 = reader.ReadInt32();
                weight.boneIndex1 = reader.ReadInt32();
                weight.boneIndex2 = reader.ReadInt32();
                weight.boneIndex3 = reader.ReadInt32();
                weights[i] = weight;
            }

            var bindposes = new Il2CppStructArray<Matrix4x4>(boneCount);
            for (int i = 0; i < boneCount; i++)
            {
                Matrix4x4 matrix = default;
                matrix.m00 = reader.ReadSingle();
                matrix.m01 = reader.ReadSingle();
                matrix.m02 = reader.ReadSingle();
                matrix.m03 = reader.ReadSingle();
                matrix.m10 = reader.ReadSingle();
                matrix.m11 = reader.ReadSingle();
                matrix.m12 = reader.ReadSingle();
                matrix.m13 = reader.ReadSingle();
                matrix.m20 = reader.ReadSingle();
                matrix.m21 = reader.ReadSingle();
                matrix.m22 = reader.ReadSingle();
                matrix.m23 = reader.ReadSingle();
                matrix.m30 = reader.ReadSingle();
                matrix.m31 = reader.ReadSingle();
                matrix.m32 = reader.ReadSingle();
                matrix.m33 = reader.ReadSingle();
                bindposes[i] = matrix;
            }

            var triangles = new Il2CppStructArray<int>[submeshCount];
            for (int submesh = 0; submesh < submeshCount; submesh++)
            {
                int indexCount = reader.ReadInt32();
                Require(indexCount > 0 && indexCount % 3 == 0,
                    "GRLM submesh " + submesh + " has invalid index count " + indexCount + ".");
                var indices = new Il2CppStructArray<int>(indexCount);
                for (int i = 0; i < indexCount; i++)
                {
                    int index = reader.ReadInt32();
                    Require(index >= 0 && index < vertexCount,
                        "GRLM submesh " + submesh + " contains out-of-range index " + index + ".");
                    indices[i] = index;
                }
                triangles[submesh] = indices;
            }

            Require(stream.Position == stream.Length, "GRLM contains unexpected trailing bytes.");

            var mesh = new Mesh { name = "Legolas_body_geo" };
            mesh.vertices = positions;
            mesh.normals = normals;
            mesh.uv = uv;
            mesh.boneWeights = weights;
            mesh.bindposes = bindposes;
            mesh.subMeshCount = submeshCount;
            for (int submesh = 0; submesh < submeshCount; submesh++)
                mesh.SetTriangles(triangles[submesh], submesh);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void RequireMagic(BinaryReader reader, string expected)
        {
            byte[] bytes = reader.ReadBytes(expected.Length);
            Require(bytes.Length == expected.Length && Encoding.ASCII.GetString(bytes) == expected,
                "Invalid GRLM magic.");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition)
                throw new InvalidDataException(message);
        }
    }
}
