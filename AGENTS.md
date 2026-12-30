# ARISE_AR_APP 交接 · simulation

本文件覆盖纯仿真客户端。先读[Quest 交互设计](Docs/Simulation.md)，再对照 [ARISE 主机交接](https://github.com/Seeple/ARISE/blob/simulation/AGENTS.md) 与[实验方案](https://github.com/Seeple/ARISE/blob/simulation/docs/simulation/pure-simulation-host.md)。主机在 MuJoCo 推进物理，下一阶段用 robosuite 定义任务。Unity 负责本地双眼渲染、房间内摆放、选点和编辑回传。无需实体机器人。

**2026-12-30 核查基线**　[客户端 `3155261`](https://github.com/Seeple/ARISE_AR_APP/commit/3155261647bbc096540320a5575308271ec9b711) 配 [主机 `0fe4bb3`](https://github.com/Seeple/ARISE/commit/0fe4bb3d45cfa6fbbcfde92be0272541ac986de2)。两侧使用 `simulation`，开工先核对 `git status -sb` 和 `git log -1`。此版只核对了客户端源码、场景序列化配置和主机回环，尚未验证 Unity 导入、Android 构建或 Quest 佩戴效果。已有 [APK 发行记录](Docs/APK_Releases.md) 对应更早的版本。

## 最短联调路径

1. 按 [ProjectVersion.txt](ProjectSettings/ProjectVersion.txt) 使用 Unity `2022.3.34f1c1` 和 Android 构建模块。检查 [Build Settings](ProjectSettings/EditorBuildSettings.asset) 启用了 [Teleoperation.unity](Assets/Scenes/Teleoperation.unity)。沿用 `Main`、`Calibration` 和 `OVRCameraRig`。构建步骤见 [Build.md](Docs/Build.md)，取代码时要切到 `simulation`。
2. 工作站按[主机交接](https://github.com/Seeple/ARISE/blob/simulation/AGENTS.md) 安装依赖。示例命令在 **ARISE 仓库**运行，将 `192.0.2.10` 换成头显或运行 Editor 的电脑地址。同机用 `127.0.0.1`。可信局域网内开放相应方向的端口。
3. 在 `Main / VRController` 或头显键盘填**工作站**地址。场景保存的 HTTP 端口为 `8082`，以下命令显式匹配。若主机保留 CLI 默认 `8010`，也要修改 Inspector 中的端口。键盘的 `RefreshIP` 只改地址。
4. 在工作站查 `GET /health`、`GET /state`、`GET /plan`。先确认状态和预测点下行，再排查回传。`/health` 成功不能证明 UDP 已到达或编辑已接受。

```powershell
# 假定已按主机指南创建 .venv
& ".venv/Scripts/python.exe" -m arise.simulation.demo --engine mujoco --host 0.0.0.0 --port 8082 --vr-ip 192.0.2.10
# 另开终端
Invoke-RestMethod http://127.0.0.1:8082/health
```

**当前限制**　主机可以发送示意臂位姿和示例轨迹。默认启动没有注入 `UnityMessageDecoder`，`POST /unity` 会返回 503。`VRController.CollectAndSend` 调用 `PostAsync` 后没有读取结果。用主机日志和 `/state` 判断是否进入编辑状态，不要以手势高亮作为执行证据。

## 数据流与定位入口

| 方向与格式 | 消费者 | 实际字段与约定 |
| --- | --- | --- |
| 主机 → UDP 10007，UTF-8 JSON | [SimulationRobotRenderer.cs](Assets/Scripts/SimulationRobotRenderer.cs) | `simulation_state` v1，`links[].name / position / quaternion`，四元数 **xyzw**。当前按数组顺序连线，`tcp.gripper_width` 不驱动实体夹爪 |
| 主机 → UDP 10006，BSON | [ActionChunkVisualizer.cs](Assets/Scripts/ActionChunkVisualizer.cs) 中的 `ChunkVisualizer` | `TrajectoryData.points[]`，`x/y/z`、`hasQuaternion`、`qx/qy/qz/qw`、`gripperWidth`。旧格式仅有欧拉角时以度为单位。`timestamp` 是观测时间（秒） |
| 主机 → UDP 10001，BSON | [VisualizationServer.cs](Assets/Scripts/VisualizationServer.cs) | `leftRobotTCP = [x,y,z,qw,qx,qy,qz]`，`leftGripperState[0]` 为开口。`showRobotTcpGhost` 默认关闭 |
| Quest → HTTP POST `/unity`，JSON | [VRController.cs](Assets/Scripts/VRController.cs) → [UnityMessageDecoder](https://github.com/Seeple/ARISE/blob/simulation/src/arise/vr/unity.py) | `leftHand / rightHand / headPos / headQuat / trajectoryEdit` 等。`editedPointQuat` 和头手四元数是 **wxyz**。`trajectoryEdit.selectedPointIndex` 指原始策略点 |

位置与夹爪宽度用米。10007 的 `timestamp_ns` 取主机仿真时钟，HTTP 的 `timestamp` 取 Unity `Time.time`，两者不能直接相减计算网络延时。10006 与 10001 依赖主机可选 VR 栈。有臂无轨迹时先查 [SimulationUdpPublisher](https://github.com/Seeple/ARISE/blob/simulation/src/arise/simulation/transport.py) 的 `_trajectory_error`。

### 无头显也可发送一帧

在 Editor 进入 Play 并监听 10007 时，停止其他发送端，在同机 PowerShell 运行。下例的两点是**已按 Unity 本地坐标写好的测试数据**，只用于检查收包和几何。若要在 Quest 检查，替换目标 IP。

```powershell
$packet = @'
{
  "type": "simulation_state", "version": 1,
  "scene_id": "test", "scene_generation": 1, "episode_id": "probe", "seq": 12,
  "timestamp_ns": 500000000,
  "links": [
    {"name":"base","position":[0,0,0],"quaternion":[0,0,0,1]},
    {"name":"tool","position":[0.30,0.28,0.10],"quaternion":[0,0,0,1]}
  ],
  "tcp":{"position":[0.30,0.28,0.10],"quaternion":[0,0,0,1],"gripper_width":0.04}
}
'@
$udp = [System.Net.Sockets.UdpClient]::new()
try {
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($packet)
    [void]$udp.Send($bytes, $bytes.Length, "127.0.0.1", 10007)
} finally {
    $udp.Dispose()
}
```

示例已通过 PowerShell 本机 UDP 回环，尚待在 Editor 检查 `ARISE Simulation Robot` 根下是否出现两个球和一根连杆。这个包没有发送轨迹。检查 Unity 控制台中的 `SimulationRobotRenderer failed to bind UDP` 或 `packet error`。若另行启用 [CubeVisualizer](Assets/Scripts/CubeVisualizer.cs)，注意它也默认使用 10007。

## 下一轮改动与通过条件

### 1. 把三路状态画到同一位置

- 收包线程只保留最后到达的快照。`Update → ApplyState` 在主线程更新。`GetOrCreate` 设了半径，随后 `segment.localScale` 把 X、Z 写成 `1f`。修复时按 Unity 原生圆柱的直径 1、高度 2 设置 `(2r, length/2, 2r)`。默认 `linkRadius=0.025 m` 应得到 5 cm 直径。单帧测试的连杆中点应为 `(0.15,0.14,0.05)`。
- [Calibration.cs](Assets/Scripts/Calibration.cs) 只处理房间内摆放。状态、TCP 和未来点使用同一根节点与局部尺度。检查 `renderRoot` 的回退分支，以及轨迹容器 `SetParent` 是否意外保留了世界偏移。上行的 `TransformToAlignSpace` 已经移除摆放变换。
- 主机现有 10007 发送原始仿真数值，10006 和 10001 使用 `IdentityTransform`。建议由主机一次性完成 Z 向上右手系与 Unity Y 向上左手系的转换。若沿用[主机现有坐标实现](https://github.com/Seeple/ARISE/blob/simulation/src/arise/vr/coordinates.py)且机器人基座与世界重合，位置应为 `(x,y,z) → (-y,z,x)`。用三个轴的正向位移、非零旋转和不同校准角逐一验证往返。四元数重排本身不能完成坐标系转换。
- 目标方案是以稳定的刚体名绑定预置网格、局部偏移与单位。先验证 Panda 的连杆、两指、桌子和方块，允许分支拓扑。父节点若跟随上级运动，就要把世界位姿转为相对父级位姿。避免叠加两次父级运动。当前 [AG-160-95](Docs/AG16095_Gripper.md) 只是缩小的未来标记，模型基准参见 [TCP 说明](Docs/Calibration_TCP_2026-11-08.md)。

### 2. 确认拖动真正改变主机计划

1. 核对 [Mykeyboard.cs](Assets/Scripts/Mykeyboard.cs) 的提示和 `VRController.FillControllerChannels`。场景 `LRinverse=1` 将右侧物理扳机写入 `leftHand.triggerState`，不交换按钮数组。可在运行时切换。以日志 `[ARISE Input]` 和实际包为准。主机按该字段的上升沿切换整轮编辑。
2. 确认主机返回 `WAITING_FOR_EDIT`，读取 `/state` 的 `intervention.anchor_index`。只允许选择后面的点。右手捏合触发 `trajectoryEdit.isEditing`。同次拖动相对第一次选中姿态计算偏移，松开后可再次选择。下一次拖动可产生 `revision`。在 [放大地图](Assets/Scripts/MagnifiedTrajectoryMap.cs) 上也要还原到原轨迹索引和实际位移。
3. 查看 `/plan` 验证草稿，`/state` 验证物理时间保持冻结。结束整轮编辑后应只出现一次 `EXECUTING_EDIT`，完成后回到 `NORMAL_INFERENCE`。未收到主机确认时保持待确认状态。区分被拒绝的请求、断线和有效的空更新，避免盲目重发扳机操作。

### 3. 防止过期包、跨局编辑和头显卡顿

- 尚未实现的接收规则建议如下。按场景版本和局标识隔离缓存，同一局只收递增 `seq`。新局由明确的会话切换确认，清理旧模型、选点、ghost 和放大地图。延迟到达的旧局包不能触发切回。用 `12 → 14 → 13`、重复帧、重连和旧局迟到包做回归。
- 当前 `scene_generation / episode_id / seq` 只在 10007 下发，接收类未使用。10006 和编辑消息还缺统一的计划标识。跨仓扩展时显式传递局、计划和修订标识，保持真机旧包兼容。场景网格通过本地资源或可靠传输加载，状态流只发动态数据。
- 真机测试记录两仓提交、Unity 版本、构建号、设备刷新率、帧时间和编辑往返延迟。检查两眼、遮挡、头部移动和重连。`ChunkVisualizer` 会随每次更新重建轨迹，先用 Profiler 核实开销，再决定缓存或复用对象。区分 Editor、APK 构建、头显观察与完整闭环四种证据。

协议和默认值变化时，同步更新本文、[交互设计](Docs/Simulation.md)和[主机交接](https://github.com/Seeple/ARISE/blob/simulation/AGENTS.md)，保留一份能复现问题的最小输入。
