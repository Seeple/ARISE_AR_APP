# ARISE pure simulation viewer

The `simulation` branch can render a robot state produced without a physical
robot. The host sends a JSON snapshot to UDP port `10007`.

The `Teleoperation` scene has `SimulationRobotRenderer` mounted on its `Main`
object. It creates a lightweight arm from spheres and cylinders, parents it to
the existing `Calibration` transform, and updates it on Unity's main thread.
The existing `ActionChunkVisualizer` continues to receive ARISE BSON
`TrajectoryData` on UDP port `10006`. `VRController` continues to send drag
events to the host's `/unity` endpoint.

## Host command

From the ARISE repository, install the simulation and VR extras and start the
host with the Quest IP as the UDP destination.

```powershell
python -m pip install -e ".[simulation,vr]"
$env:PYTHONPATH = "src"
python -m arise.simulation.demo --engine mujoco --port 8010 --vr-ip <QUEST_IP>
```

For a protocol-only run on a machine without MuJoCo, use
`--engine kinematic --no-server`. The HTTP event endpoint is on the host at
`http://<HOST_IP>:8010/events`, and the Unity message endpoint is
`http://<HOST_IP>:8010/unity`.

## Packet shape

The renderer consumes the following fields. Link quaternions use Unity's
`x,y,z,w` order.

```json
{
  "type": "simulation_state",
  "seq": 12,
  "links": [
    {"name": "base", "position": [0, 0, 0], "quaternion": [0, 0, 0, 1]},
    {"name": "tool", "position": [0.3, 0, 0.28], "quaternion": [0, 0, 0, 1]}
  ],
  "tcp": {
    "position": [0.3, 0, 0.28],
    "quaternion": [0, 0, 0, 1],
    "gripper_width": 0.04
  }
}
```

The current renderer keeps the latest packet only. `scene_id`,
`scene_generation`, `episode_id`, and `seq` are included by the host so a
future version can reject stale packets during scene changes or reconnects.

## Unity build check

Open the project with Unity `2022.3.34f1c1`, select
`Assets/Scenes/Teleoperation.unity`, and build the normal Quest target. The
renderer does not require a robot SDK or a physical robot. It uses the same
calibration root as the existing teleoperation scene.

