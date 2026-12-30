using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;

// Visuals only. Physics, contact, object poses and the TCP belong to robosuite.
public sealed class Rizon4Scene : MonoBehaviour
{
    public static Rizon4Scene Active { get; private set; }
    private readonly Dictionary<string, Transform> links = new Dictionary<string, Transform>();
    private readonly List<Object> owned = new List<Object>();
    private Transform cube;
    private Material ghost;

    Material Paint(Color color)
    {
        var mat = new Material(Shader.Find("Standard")) { color = color };
        owned.Add(mat);
        return mat;
    }

    public Transform Box(string label, Vector3 p, Vector3 size, Color tint)
    {
        var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = label;
        box.GetComponent<Collider>().enabled = false;
        box.transform.SetParent(transform, false);
        box.transform.localPosition = p;
        box.transform.localScale = size;
        box.GetComponent<Renderer>().sharedMaterial = Paint(tint);
        return box.transform;
    }

    public void Build()
    {
        var paint = new[] { Paint(new Color32(38,52,65,255)), Paint(new Color32(240,241,239,255)) };
        ghost = Paint(new Color(0,.9f,.94f,.23f));
        ghost.SetFloat("_Mode", 2);
        ghost.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        ghost.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        ghost.SetInt("_ZWrite", 0);
        ghost.EnableKeyword("_ALPHABLEND_ON");
        ghost.renderQueue = 3000;
        var data = Resources.Load<TextAsset>("Rizon4");
        using (var r = new BinaryReader(new MemoryStream(data.bytes)))
        {
            if (Encoding.ASCII.GetString(r.ReadBytes(4)) != "RZN1") throw new InvalidDataException();
            int count = r.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                string key = Encoding.ASCII.GetString(r.ReadBytes(r.ReadByte()));
                int color = r.ReadByte();
                var vertices = new Vector3[r.ReadInt32()];
                var triangles = new int[r.ReadInt32()];
                // Packet rotation is A R S. Reflect local y by S and reverse winding.
                for (int j = 0; j < vertices.Length; j++)
                    vertices[j] = new Vector3(r.ReadSingle(), -r.ReadSingle(), r.ReadSingle());
                for (int j = 0; j < triangles.Length; j += 3)
                {
                    triangles[j] = r.ReadInt32();
                    triangles[j+2] = r.ReadInt32();
                    triangles[j+1] = r.ReadInt32();
                }
                var mesh = new Mesh { name = key, vertices = vertices, triangles = triangles };
                mesh.RecalculateNormals();
                owned.Add(mesh);
                if (!links.TryGetValue(key, out var link))
                {
                    link = new GameObject(key).transform;
                    link.SetParent(transform, false);
                    links.Add(key, link);
                }
                var part = new GameObject("Visual");
                part.transform.SetParent(link, false);
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                part.AddComponent<MeshRenderer>().sharedMaterial = paint[color];
            }
        }
        Box("Lift", new Vector3(0,.775f,0), new Vector3(.94f,.05f,1.4f), new Color32(173,188,193,255));
        foreach (float x in new[]{-.4f,.4f})
            foreach (float z in new[]{-.63f,.63f})
                Box("Leg", new Vector3(x,.375f,z), new Vector3(.055f,.75f,.055f), Color.gray);
        cube = Box("cube", Vector3.zero, Vector3.one, new Color32(241,106,39,255));
        Active = this;
    }

    static Vector3 Vector(JToken p) => new Vector3((float)p[0], (float)p[1], (float)p[2]);

    public void Apply(JObject state)
    {
        foreach (var field in new[]{"links","objects"})
            foreach (var item in state[field])
            {
                string key = (string)item["name"];
                Transform t;
                if (key == "cube") { t = cube; t.localScale = Vector(item["size"]); }
                else if (!links.TryGetValue(key, out t)) continue;
                var q = item["quaternion"];
                t.localPosition = Vector(item["position"]);
                t.localRotation = new Quaternion((float)q[0],(float)q[1],(float)q[2],(float)q[3]);
            }
    }

    public GameObject CreateGhost(Transform parent, string label)
    {
        var root = new GameObject(label);
        root.transform.SetParent(parent, false);
        foreach (string key in new[]{"hand","leftfinger","rightfinger"})
        {
            var part = Instantiate(links[key], root.transform, false);
            part.name = key;
            part.localPosition = new Vector3(0,0,-.097f);
            part.localRotation = key == "hand" ? Quaternion.identity : Quaternion.Euler(0,0,-90);
            foreach (var renderer in part.GetComponentsInChildren<Renderer>())
            {
                renderer.sharedMaterial = ghost;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
        }
        SetWidth(root.transform, .08f);
        return root;
    }

    public static void SetWidth(Transform root, float width)
    {
        float half = Mathf.Clamp(width, 0, .08f) * .5f;
        root.Find("leftfinger").localPosition = new Vector3(-half,0,.0524f-.097f);
        root.Find("rightfinger").localPosition = new Vector3(half,0,.0524f-.097f);
    }

    void OnDestroy()
    {
        if (Active == this) Active = null;
        foreach (var asset in owned)
            if (Application.isPlaying) Destroy(asset); else DestroyImmediate(asset);
    }
}
