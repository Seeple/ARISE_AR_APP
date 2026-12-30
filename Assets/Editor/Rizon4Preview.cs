using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class Rizon4Preview
{
    // Command line: -batchmode -quit -executeMethod Rizon4Preview.Capture -ariseFrame <frame.json>
    [MenuItem("ARISE/Preview Rizon 4 frame")]
    public static void Capture()
    {
        var args = System.Environment.GetCommandLineArgs();
        int index = System.Array.IndexOf(args, "-ariseFrame");
        string path = index < 0 ? EditorUtility.OpenFilePanel("Frame", "", "json") : args[index+1];
        if (string.IsNullOrEmpty(path)) return;
        var frame = JObject.Parse(File.ReadAllText(path));
        var folder = Path.GetDirectoryName(Path.GetFullPath(path));
        var scene = EditorSceneManager.NewPreviewScene();
        var root = new GameObject("Lift preview");
        SceneManager.MoveGameObjectToScene(root, scene);
        try
        {
            var rig = root.AddComponent<Rizon4Scene>();
            rig.Build();
            rig.Apply((JObject)frame["state"]);
            rig.Box("Floor", new Vector3(0,-.025f,0), new Vector3(7,.05f,7), Color.gray);
            rig.Box("Wall", new Vector3(-2,1.5f,0), new Vector3(.1f,3,6), Color.white);
            rig.Box("Wall", new Vector3(0,1.5f,-2.6f), new Vector3(6,3,.1f), Color.white);
            for (int k=-3; k<=3; k++)
                rig.Box("Cabinet", new Vector3(.6f*k,.45f,-2.2f), new Vector3(.59f,.9f,.58f), new Color(.3f,.45f,.5f));
            rig.Box("Counter", new Vector3(0,.925f,-2.2f), new Vector3(4.2f,.05f,.65f), Color.white);
            var light = new GameObject("Key").AddComponent<Light>();
            light.transform.SetParent(root.transform,false);
            light.type = LightType.Directional;
            light.shadows = LightShadows.Soft;
            light.transform.rotation = Quaternion.LookRotation(new Vector3(-3,-5,-2));
            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.transform.SetParent(root.transform,false);
            camera.scene = scene;
            camera.enabled = false;
            camera.nearClipPlane = .015f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.82f,.89f,.93f);
            camera.fieldOfView = 38;
            camera.transform.position = new Vector3(2.02f,1.68f,1.26f);
            camera.transform.LookAt(new Vector3(0,.88f,-.12f));
            Save(camera, Path.Combine(folder,"unity-room.png"));
            var points = (JArray)frame["trajectory"]["points"];
            for (int i=0; i<points.Count; i++)
            {
                var p = points[i];
                var position = new Vector3((float)p["x"],(float)p["y"],(float)p["z"]);
                rig.Box("Point",position,Vector3.one * (i==20?.013f:.006f),
                    i==20 ? Color.yellow : i<20 ? Color.cyan : Color.blue);
                if (i != 20) continue;
                var hand = rig.CreateGhost(root.transform,"Target");
                hand.transform.localPosition = position;
                hand.transform.localRotation = new Quaternion((float)p["qx"],(float)p["qy"],(float)p["qz"],(float)p["qw"]);
                Rizon4Scene.SetWidth(hand.transform,(float)p["gripperWidth"]);
            }
            camera.fieldOfView = 42;
            camera.transform.position = new Vector3(.55f,1.21f,.22f);
            camera.transform.LookAt(new Vector3(0,.945f,-.046f));
            Save(camera, Path.Combine(folder,"unity-eye.png"));
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    static void Save(Camera camera, string path)
    {
        var previous = RenderTexture.active;
        var target = RenderTexture.GetTemporary(1920,1080,24,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Default,4);
        var texture = new Texture2D(1920,1080,TextureFormat.RGB24,false);
        try
        {
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;
            texture.ReadPixels(new Rect(0,0,1920,1080),0,0);
            texture.Apply();
            File.WriteAllBytes(path,texture.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = previous;
            camera.targetTexture = null;
            RenderTexture.ReleaseTemporary(target);
            Object.DestroyImmediate(texture);
        }
    }
}
