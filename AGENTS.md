# ARISE_AR_APP 交接 · simulation

配套 [ARISE 主机](https://github.com/Seeple/ARISE/blob/simulation/docs/simulation/rizon4-lift.md) 和[设计说明](Docs/Simulation.md)，两侧切到 `simulation`。先核对工作树和最近提交。无需实体机器人。

## 无头显验收

- 在 Unity 菜单 `ARISE/Preview Rizon 4 frame` 选择 [Docs/Rizon4Frame.json](Docs/Rizon4Frame.json)。[预览脚本](Assets/Editor/Rizon4Preview.cs) 创建独立 PreviewScene，按原尺寸加载工作台、模型和方块，在输入文件旁输出 unity-room.png 与 unity-eye.png。建议先复制到临时目录。也可用 `Unity.exe -batchmode -quit -projectPath <工程绝对路径> -executeMethod Rizon4Preview.Capture -ariseFrame <帧绝对路径>`，保留图形设备。
- 已用 2022.3.62f1c1 的 Roslyn 和 Unity 引用、同机另一项目编译的 Oculus.VR 及 UnityEngine.UI 完成相关 C# 静态编译。Editor 启动返回 `No valid Unity Editor license found`。还需有效授权下的工程导入、截图、Android 和 Quest 验证。主机已通过合成手势和浏览器回传测试。
- [Rizon4Scene](Assets/Scripts/Rizon4Scene.cs) 读取 Assets/Resources/Rizon4.bytes，17 个可视网格绑定 11 个刚体。主机工具 tools/simulation/export_rizon4.py --steps 17 可再生成。上游模型与修改说明见 [设计](Docs/Simulation.md)。改结构时同步两仓版本及示例帧。


## 最短联调路径

1. 按 [ProjectVersion.txt](ProjectSettings/ProjectVersion.txt) 使用 Unity `2022.3.34f1c1` 和 Android 构建模块。检查 [Build Settings](ProjectSettings/EditorBuildSettings.asset) 启用了 [Teleoperation.unity](Assets/Scenes/Teleoperation.unity)。沿用 `Main`、`Calibration` 和 `OVRCameraRig`。构建步骤见 [Build.md](Docs/Build.md)，取代码时要切到 `simulation`。
2. 工作站按[主机交接](https://github.com/Seeple/ARISE/blob/simulation/AGENTS.md) 安装依赖。示例命令在 **ARISE 仓库**运行，将 `192.0.2.10` 换成头显或运行 Editor 的电脑地址。同机用 `127.0.0.1`。可信局域网内开放相应方向的端口。
3. 在 `Main / VRController` 或头显键盘填**工作站**地址。场景保存的 HTTP 端口为 `8082`，以下命令显式匹配。若主机保留 CLI 默认 `8010`，也要修改 Inspector 中的端口。键盘的 `RefreshIP` 只改地址。
4. 在工作站查 `GET /health`、`GET /state`、`GET /plan`。先确认状态和预测点下行，再排查回传。`/health` 成功不能证明 UDP 已到达或编辑已接受。

```powershell
# 假定已按主机指南创建 .venv
& ".venv/Scripts/python.exe" -m arise.simulation.demo --engine rizon4 --miss-m .08 --host 0.0.0.0 --port 8082 --vr-ip 192.0.2.10
# 另开终端
Invoke-RestMethod http://127.0.0.1:8082/health
```

**当前限制**　主机按需构造解码器。可通过 /health 检查可选依赖。`VRController.CollectAndSend` 调用 `PostAsync` 后没有读取结果。用主机日志和 `/state` 判断是否进入编辑状态，不要以手势高亮作为执行证据。

## 数据流与定位入口

| 方向与格式 | 消费者 | 实际字段与约定 |
| --- | --- | --- |
| 主机 → UDP 10007，UTF-8 JSON | [SimulationRobotRenderer.cs](Assets/Scripts/SimulationRobotRenderer.cs) | `simulation_state` v1，`links[].name / position / quaternion`，四元数 **xyzw**。Rizon 4 按名称驱动两指和连杆，objects 包含方块位姿和全尺寸，旧引擎保留连线 |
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
- 主机三路统一将世界坐标转换为 Unity 的 `(-y,z,x)`。姿态已换轴，局部网格反射 Y 并交换三角形绕序。只在一个共同根节点上做房间摆放。
- 对照 frame.json 检查方块、双指、TCP 和幽灵夹爪。Rizon 模式下隐藏 AG-160-95，首次闭合前的点和当前选点使用全尺寸平行夹爪。

### 2. 确认拖动真正改变主机计划

1. 核对 [Mykeyboard.cs](Assets/Scripts/Mykeyboard.cs) 的提示和 `VRController.FillControllerChannels`。场景 `LRinverse=1` 将右侧物理扳机写入 `leftHand.triggerState`，不交换按钮数组。可在运行时切换。以日志 `[ARISE Input]` 和实际包为准。主机按该字段的上升沿切换整轮编辑。
2. 确认主机返回 `WAITING_FOR_EDIT`，读取 `/state` 的 `intervention.anchor_index`。只允许选择后面的点。右手捏合触发 `trajectoryEdit.isEditing`。同次拖动相对第一次选中姿态计算偏移，松开后可再次选择。下一次拖动可产生 `revision`。在 [放大地图](Assets/Scripts/MagnifiedTrajectoryMap.cs) 上也要还原到原轨迹索引和实际位移。
3. 查看 `/plan` 验证草稿，`/state` 验证物理时间保持冻结。结束整轮编辑后应只出现一次 `EXECUTING_EDIT`，完成后回到 `NORMAL_INFERENCE`。未收到主机确认时保持待确认状态。区分被拒绝的请求、断线和有效的空更新，避免盲目重发扳机操作。

### 3. 防止过期包、跨局编辑和头显卡顿

- 后续完善会话控制。按场景版本和局标识隔离缓存，同一局只收递增 `seq`。新局由明确的会话切换确认，清理旧模型、选点、ghost 和放大地图。延迟到达的旧局包不能触发切回。用 `12 → 14 → 13`、重复帧、重连和旧局迟到包做回归。
- 当前 `scene_generation / episode_id / seq` 只在 10007 下发，接收类已检查局和序号。10006 和编辑消息还缺统一的计划标识。跨仓扩展时显式传递局、计划和修订标识，保持真机旧包兼容。场景网格通过本地资源或可靠传输加载，状态流只发动态数据。
- 真机测试记录两仓提交、Unity 版本、构建号、设备刷新率、帧时间和编辑往返延迟。检查两眼、遮挡、头部移动和重连。`ChunkVisualizer` 在 Rizon 4 模式跳过相同点列，点列变化时重建轨迹，先用 Profiler 核实开销，再决定缓存或复用对象。区分 Editor、APK 构建、头显观察与完整闭环四种证据。

协议和默认值变化时，同步更新本文、[交互设计](Docs/Simulation.md)和[主机交接](https://github.com/Seeple/ARISE/blob/simulation/AGENTS.md)，保留一份能复现问题的最小输入。
