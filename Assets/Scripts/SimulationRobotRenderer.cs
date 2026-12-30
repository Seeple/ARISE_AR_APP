using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

/// <summary>
/// Renders the robot link poses sent by the ARISE pure simulation host.
///
/// The host owns policy inference and simulation state.  This component only
/// receives the latest snapshot and poses the visual meshes (primitive fallback)
/// in the existing calibrated Unity frame.  The regular ActionChunkVisualizer
/// and VRController continue to handle trajectory display and drag editing.
/// </summary>
public class SimulationRobotRenderer : MonoBehaviour
{
    [Header("Simulation UDP")]
    public int port = 10007;
    public bool renderOnStart = true;

    [Header("Appearance")]
    public float linkRadius = 0.025f;
    public float jointRadius = 0.035f;
    public Color linkColor = new Color(0.1f, 0.55f, 1.0f, 0.9f);
    public Color jointColor = new Color(0.95f, 0.75f, 0.15f, 1.0f);
    public Transform renderRoot;

    private UdpClient receiver;
    private Thread receiveThread;
    private readonly object stateLock = new object();
    private JObject pendingState;
    private volatile bool stopping;
    private Rizon4Scene rizon;
    private long latest = -1;
    private string episode;
    private readonly HashSet<string> retired = new HashSet<string>();
    private readonly Dictionary<string, Transform> joints = new Dictionary<string, Transform>();
    private readonly Dictionary<string, Transform> links = new Dictionary<string, Transform>();
    private Transform armRoot;

    [Serializable]
    private class SimulationState
    {
        public string type;
        public List<SimulationLink> links;
        public SimulationTcp tcp;
    }

    [Serializable]
    private class SimulationLink
    {
        public string name;
        public List<float> position;
        public List<float> quaternion;
    }

    [Serializable]
    private class SimulationTcp
    {
        public List<float> position;
        public List<float> quaternion;
        public float gripper_width;
    }

    private void Start()
    {
        if (renderOnStart) StartReceiver();
    }

    public void StartReceiver()
    {
        if (receiveThread != null) return;
        renderRoot = renderRoot != null ? renderRoot : FindCalibrationRoot();
        armRoot = new GameObject("ARISE Simulation Robot").transform;
        armRoot.SetParent(renderRoot != null ? renderRoot : transform, false);
        receiveThread = new Thread(ReceiveLoop) { IsBackground = true, Name = "ARISE-Simulation-UDP" };
        receiveThread.Start();
    }

    private Transform FindCalibrationRoot()
    {
        if (Calibration.instance != null) return Calibration.instance.transform;
        return transform;
    }

    private void ReceiveLoop()
    {
        try
        {
            receiver = new UdpClient(port);
            receiver.Client.ReceiveTimeout = 500;
            var endpoint = new IPEndPoint(IPAddress.Any, 0);
            while (!stopping)
            {
                try
                {
                    byte[] bytes = receiver.Receive(ref endpoint);
                    string json = Encoding.UTF8.GetString(bytes);
                    JObject state = JObject.Parse(json);
                    if (state["links"] is JArray && (string)state["type"] == "simulation_state")
                    {
                        string next = (string)state["episode_id"];
                        long seq = (long?)state["seq"] ?? latest + 1;
                        if (next != episode)
                        {
                            if (retired.Contains(next)) continue;
                            if (episode != null) retired.Add(episode);
                            episode = next;
                            latest = -1;
                        }
                        if (seq <= latest) continue;
                        latest = seq;
                        lock (stateLock) pendingState = state;
                    }
                }
                catch (SocketException) { }
                catch (Exception exception)
                {
                    Debug.LogWarning("SimulationRobotRenderer packet error: " + exception.Message);
                }
            }
        }
        catch (Exception exception)
        {
            if (!stopping) Debug.LogError("SimulationRobotRenderer failed to bind UDP: " + exception.Message);
        }
    }

    private void Update()
    {
        JObject state = null;
        lock (stateLock)
        {
            if (pendingState != null)
            {
                state = pendingState;
                pendingState = null;
            }
        }
        if (state == null) return;
        bool useMesh = (string)state["scene_id"] == "rizon4-lift-v1";
        armRoot.gameObject.SetActive(!useMesh);
        if (!useMesh)
        {
            if (rizon != null) Destroy(rizon.gameObject);
            ApplyState(state.ToObject<SimulationState>());
            return;
        }
        if (rizon == null)
        {
            rizon = new GameObject("Rizon 4 Lift").AddComponent<Rizon4Scene>();
            rizon.transform.SetParent(armRoot.parent, false);
            rizon.Build();
        }
        rizon.Apply(state);
    }

    private void ApplyState(SimulationState state)
    {
        for (int index = 0; index < state.links.Count; index++)
        {
            SimulationLink link = state.links[index];
            if (link.position == null || link.position.Count < 3) continue;
            Transform joint = GetOrCreate(joints, "joint_" + link.name, PrimitiveType.Sphere, jointRadius, jointColor);
            joint.localPosition = ToVector3(link.position);
            if (link.quaternion != null && link.quaternion.Count >= 4)
                joint.localRotation = ToQuaternion(link.quaternion);

            if (index == 0) continue;
            SimulationLink previous = state.links[index - 1];
            if (previous.position == null || previous.position.Count < 3) continue;
            Transform segment = GetOrCreate(links, "link_" + link.name, PrimitiveType.Cylinder, linkRadius, linkColor);
            Vector3 start = ToVector3(previous.position);
            Vector3 end = ToVector3(link.position);
            Vector3 delta = end - start;
            segment.localPosition = (start + end) * 0.5f;
            segment.localRotation = delta.sqrMagnitude > 0.000001f
                ? Quaternion.FromToRotation(Vector3.up, delta)
                : Quaternion.identity;
            segment.localScale = new Vector3(linkRadius * 2, Mathf.Max(delta.magnitude * 0.5f, 0.001f), linkRadius * 2);
        }
    }

    private Transform GetOrCreate(Dictionary<string, Transform> cache, string name,
        PrimitiveType primitive, float radius, Color color)
    {
        Transform value;
        if (cache.TryGetValue(name, out value)) return value;
        GameObject objectValue = GameObject.CreatePrimitive(primitive);
        objectValue.name = name;
        value = objectValue.transform;
        value.SetParent(armRoot, false);
        if (primitive == PrimitiveType.Sphere) value.localScale = Vector3.one * radius * 2f;
        else value.localScale = new Vector3(radius, 0.5f, radius);
        Renderer renderer = objectValue.GetComponent<Renderer>();
        if (renderer != null)
        {
            renderer.material = new Material(Shader.Find("Standard"));
            renderer.material.color = color;
        }
        Collider collider = objectValue.GetComponent<Collider>();
        if (collider != null) Destroy(collider);
        cache[name] = value;
        return value;
    }

    private static Vector3 ToVector3(List<float> value)
    {
        return new Vector3(value[0], value[1], value[2]);
    }

    private static Quaternion ToQuaternion(List<float> value)
    {
        return new Quaternion(value[0], value[1], value[2], value[3]);
    }

    private void OnDestroy()
    {
        stopping = true;
        if (armRoot != null) Destroy(armRoot.gameObject);
        if (rizon != null) Destroy(rizon.gameObject);
        if (receiver != null) receiver.Close();
        if (receiveThread != null && receiveThread.IsAlive) receiveThread.Join(1000);
    }
}

