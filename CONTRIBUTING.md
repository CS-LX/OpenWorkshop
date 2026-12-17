# OpenWorkshop 开发导航

新增机器部件、改变可见结构或调整动作时，先看[美术设计规范](docs/美术设计规范.md)和[同机位对照图](docs/美术对照.png)。规范说明设计取舍，[美术与装配](Art/README.md)说明怎样制作和导出。

| 要改什么 | 从哪里开始 | 怎样看出改对了 |
| --- | --- | --- |
| 外形、金属、像素密度、UV | [制造截面](Art/components.py)、[表面与图集](Art/surfaces.py) | 查看[展开检查](Art/verification.json)和[部件速查图](Art/Parts.png) |
| 轴端、安装面、分动与离合 | [安装坐标](Simulation/Mounting.cs)、[放置与选取](WorkshopBlock.cs)、[部件变换](WorkshopMeshes.cs) | 比较[六向接口](Art/Coupling.png)和[离合特写](Art/Mounts.png) |
| 传动、冲压、物流、效果 | [传动模拟](Simulation/DriveTrain.cs)、[工件交接](Simulation/WorkshopLine.cs)、[运行时画面](WorkshopRenderer.cs) | 在[玩家机位](Art/Operator.png)和[双跨车间](Art/Factory.png)观察接触、停机和复位 |
| 探杆、连杆、挡停和支线离合 | [联锁模拟](Simulation/Interlocks.cs)、[机构模型](Art/controls.py)、[联锁测试](Tests/InterlockTests.cs) | 用[双线联锁场景](Tools/WorkshopPreview/InterlockPreview.cs)检查满仓、复位和两路产量 |
| 思索教程 | [清单和调色板](Assets/Ponder/openworkshop.ponder.xml)、[公共演示动作](Assets/Ponder/workshop.common.pjs)、[场景装配](PonderAssembly.cs) | 在[思索预览](Tools/WorkshopPreview/PonderPreview.cs)中复查物品关联、装配动作和步骤回放 |
| 行为回归、装配与拍摄 | [逻辑测试](Tests/WorkshopTests.cs)、[宿主预览](Tools/WorkshopPreview/Program.cs) | 按[构建与复验](README.md#构建与复验)选择与改动对应的场景 |

提交说明里写明玩家能看出什么变化、测了哪些工况。涉及可见动作时，附同机位前后帧或一段包含启动和停止的演示。标清画面来自 Blender、宿主独立预览还是实际游玩。
