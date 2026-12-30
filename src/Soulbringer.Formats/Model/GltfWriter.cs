// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Soulbringer.Formats.Model
{
    // Writes an ObModel as glTF 2.0 (.gltf + .bin). One node and mesh per OBJS record, one primitive per
    // texture page and sidedness. Vertices are not shared (each corner has its own UV); quads become two triangles.
    // Positions are the model-space ints as floats (X, Y up, -Z): the game's frame is left-handed, glTF's is
    // right-handed, so Z is negated.
    public static class GltfWriter
    {
        // pageUris[id]: relative URI of the PNG for texture page id (0..255), e.g. "../../levels/eriv/pages/page_05.png"
        // or "../../textures/tpage77.png"; see PageUris.
        public static void Write(ObModel model, string gltfPath, string[] pageUris)
        {
            string binPath = Path.ChangeExtension(gltfPath, ".bin");
            List<byte> bin = new List<byte>();
            StringBuilder accessors = new StringBuilder();
            StringBuilder views = new StringBuilder();
            StringBuilder meshes = new StringBuilder();
            StringBuilder nodes = new StringBuilder();
            List<int> usedPages = new List<int>();
            int accessorCount = 0;
            int viewCount = 0;
            int meshCount = 0;

            for (int o = 0; o < model.Objects.Length; o++)
            {
                ObObject obj = model.Objects[o];
                // Gather faces per page.
                List<ObFace> faces = new List<ObFace>();
                for (int k = 0; k < obj.TriangleCount; k++)
                    faces.Add(model.Triangles[obj.FirstTriangle + k]);
                for (int k = 0; k < obj.QuadCount; k++)
                    faces.Add(model.Quads[obj.FirstQuad + k]);
                List<int> pages = new List<int>();   // material keys: page, +256 when the face is drawn from both sides
                for (int k = 0; k < faces.Count; k++)
                {
                    if (!pages.Contains(MaterialKey(faces[k])))
                        pages.Add(MaterialKey(faces[k]));
                }
                if (pages.Count == 0)
                    continue;
                pages.Sort();

                StringBuilder primitives = new StringBuilder();
                for (int p = 0; p < pages.Count; p++)
                {
                    int page = pages[p];
                    if (!usedPages.Contains(page))
                        usedPages.Add(page);
                    List<float> pos = new List<float>();
                    List<float> uv = new List<float>();
                    for (int k = 0; k < faces.Count; k++)
                    {
                        ObFace f = faces[k];
                        if (MaterialKey(f) != page)
                            continue;
                        AddCorner(model, obj, f, 0, pos, uv);
                        AddCorner(model, obj, f, 1, pos, uv);
                        AddCorner(model, obj, f, 2, pos, uv);
                        if (f.Corners == 4)
                        {
                            AddCorner(model, obj, f, 0, pos, uv);
                            AddCorner(model, obj, f, 2, pos, uv);
                            AddCorner(model, obj, f, 3, pos, uv);
                        }
                    }
                    int vertexCount = pos.Count / 3;
                    float[] min = new float[] { float.MaxValue, float.MaxValue, float.MaxValue };
                    float[] max = new float[] { float.MinValue, float.MinValue, float.MinValue };
                    for (int v = 0; v < vertexCount; v++)
                    {
                        for (int a = 0; a < 3; a++)
                        {
                            float value = pos[v * 3 + a];
                            if (value < min[a]) min[a] = value;
                            if (value > max[a]) max[a] = value;
                        }
                    }
                    int posView = AddView(bin, views, ref viewCount, pos);
                    int uvView = AddView(bin, views, ref viewCount, uv);
                    accessors.Append(accessors.Length > 0 ? ",\n" : "");
                    accessors.Append("    {\"bufferView\": " + posView + ", \"componentType\": 5126, \"count\": " + vertexCount +
                        ", \"type\": \"VEC3\", \"min\": [" + F(min[0]) + ", " + F(min[1]) + ", " + F(min[2]) + "], \"max\": [" +
                        F(max[0]) + ", " + F(max[1]) + ", " + F(max[2]) + "]}");
                    int posAcc = accessorCount++;
                    accessors.Append(",\n    {\"bufferView\": " + uvView + ", \"componentType\": 5126, \"count\": " + vertexCount + ", \"type\": \"VEC2\"}");
                    int uvAcc = accessorCount++;
                    primitives.Append(primitives.Length > 0 ? ", " : "");
                    primitives.Append("{\"attributes\": {\"POSITION\": " + posAcc + ", \"TEXCOORD_0\": " + uvAcc + "}, \"material\": " +
                        PageMaterialIndex(usedPages, page) + "}");
                }
                meshes.Append(meshes.Length > 0 ? ",\n" : "");
                meshes.Append("    {\"name\": \"object" + o + "\", \"primitives\": [" + primitives + "]}");
                nodes.Append(nodes.Length > 0 ? ",\n" : "");
                nodes.Append("    {\"name\": \"" + Escape(model.Name) + "_object" + o + "\", \"mesh\": " + meshCount + "}");
                meshCount++;
            }

            StringBuilder materials = new StringBuilder();
            StringBuilder textures = new StringBuilder();
            StringBuilder images = new StringBuilder();
            for (int i = 0; i < usedPages.Count; i++)
            {
                string sep = i > 0 ? ",\n" : "";
                int pageId = usedPages[i] & 255;
                string sides = usedPages[i] >= 256 ? "true" : "false";
                materials.Append(sep + "    {\"name\": \"page_" + pageId.ToString("D2") + (usedPages[i] >= 256 ? "_2s" : "") + "\", \"doubleSided\": " + sides + ", \"alphaMode\": \"MASK\", " +
                    "\"pbrMetallicRoughness\": {\"baseColorTexture\": {\"index\": " + i + "}, \"metallicFactor\": 0, \"roughnessFactor\": 1}}");
                textures.Append(sep + "    {\"source\": " + i + ", \"sampler\": 0}");
                images.Append(sep + "    {\"uri\": \"" + Escape(pageUris[pageId]) + "\"}");
            }

            StringBuilder json = new StringBuilder();
            json.Append("{\n  \"asset\": {\"version\": \"2.0\", \"generator\": \"ReSoulBringer sbtool\"},\n");
            json.Append("  \"scene\": 0,\n");
            json.Append("  \"scenes\": [{\"name\": \"" + Escape(model.Name) + "\", \"nodes\": [");
            for (int i = 0; i < meshCount; i++)
                json.Append(i > 0 ? ", " + i : i.ToString(CultureInfo.InvariantCulture));
            json.Append("]}],\n");
            json.Append("  \"nodes\": [\n" + nodes + "\n  ],\n");
            json.Append("  \"meshes\": [\n" + meshes + "\n  ],\n");
            json.Append("  \"materials\": [\n" + materials + "\n  ],\n");
            json.Append("  \"textures\": [\n" + textures + "\n  ],\n");
            json.Append("  \"images\": [\n" + images + "\n  ],\n");
            json.Append("  \"samplers\": [{\"magFilter\": 9728, \"minFilter\": 9728, \"wrapS\": 33071, \"wrapT\": 33071}],\n");
            json.Append("  \"accessors\": [\n" + accessors + "\n  ],\n");
            json.Append("  \"bufferViews\": [\n" + views + "\n  ],\n");
            json.Append("  \"buffers\": [{\"uri\": \"" + Escape(Path.GetFileName(binPath)) + "\", \"byteLength\": " + bin.Count + "}]\n}\n");

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(gltfPath)));
            File.WriteAllBytes(binPath, bin.ToArray());
            File.WriteAllText(gltfPath, json.ToString());
        }

        // Faces with flag bits 0 or 1 skip the back-face test.  // was: xform_draw_model_with_mouse_pick (0x557384)
        static int MaterialKey(ObFace f)
        {
            return f.Page + ((f.Flags & 3) != 0 ? 256 : 0);
        }

        static int PageMaterialIndex(List<int> usedPages, int page)
        {
            return usedPages.IndexOf(page);
        }

        static void AddCorner(ObModel model, ObObject obj, ObFace f, int corner, List<float> pos, List<float> uv)
        {
            ObVertex v = model.Vertices[obj.FirstVertex + f.Index[corner]];
            pos.Add(v.X);
            pos.Add(v.Y);
            pos.Add(-v.Z);
            uv.Add(f.U[corner] / 256.0f);
            uv.Add(f.V[corner] / 256.0f);
        }

        static int AddView(List<byte> bin, StringBuilder views, ref int viewCount, List<float> data)
        {
            int offset = bin.Count;
            for (int i = 0; i < data.Count; i++)
            {
                byte[] b = BitConverter.GetBytes(data[i]);
                for (int k = 0; k < 4; k++)
                    bin.Add(b[k]);
            }
            views.Append(views.Length > 0 ? ",\n" : "");
            views.Append("    {\"buffer\": 0, \"byteOffset\": " + offset + ", \"byteLength\": " + (data.Count * 4) + "}");
            return viewCount++;
        }

        static string F(float v)
        {
            return v.ToString("R", CultureInfo.InvariantCulture);
        }

        static string Escape(string s)
        {
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
    }
}
