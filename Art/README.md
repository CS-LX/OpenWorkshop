# 工业时代：反黑盒 · 美术与装配

**动手前先读[美术设计规范](../docs/美术设计规范.md)。** 先用[同机位对照图](../docs/美术对照.png)确定轮廓、明暗和识别距离，再按本文处理建模、展 UV、导出和预览。

[装配源文件](OpenWorkshop.blend) · [UV 线框](UV.png) · [游戏图集](../Assets/Workshop/Metal.png) · [几何检查结果](verification.json) · [玩家视角](Operator.png) · [运动演示](Workshop.mp4)

## 怎样确定风格

用同一个宿主渲染器、同一相机和 15 级光照，依次画出 8 个《生存战争》方块、12 个工业时代 2 设备和新增部件。对照物包括铁块、箱子、活塞、铁门、压榨机、切碎机、机床、斯特林引擎、抓取机和高级粉碎机。复验程序保留在 [WorkshopPreview](../Tools/WorkshopPreview/Program.cs)。

工业时代 2 主图集每格 32 像素。压榨机的 76、103 和 207 号格可以看到压低明度的折边、离边一两个像素的面板、少量点状紧固件和暗色开口。依此控制结构线的粗细和明暗。工坊图集独立绘制，采用每方块 64 个纹素，主接缝约 2 个纹素，细的磨损只在近处出现。

实物参照用于确定部件的形状、分区和操作位置。照片及厂商贴图均未打入模组。

- [博世力士乐的模块化装配线照片，第 1 至 2 页](https://apps.boschrexroth.com/DCUS/2023/09.22.TS5.Benefits/USA00098_2023-07_TS5_Benefits_Tech_Article_media.pdf)能看到银灰型材、暗色导向件和蓝色定位件。这里把机架留给灰阶，把固定的支路标记画成蓝底白箭头。
- [Interroll 现场的辊道和转向机构](https://www.interroll.com/fileadmin/user_upload/banner-mcp.jpg)展示了金属滚筒和深色边轨。游戏里把输送面保持开放，沿边轨铺白色双箭头，玩家能从侧面跟着读方向。
- [大陆集团对带体配方的说明](https://www.continental-industry.com/cl/en/innovation-stories/success-stories/conveyor-belt-materials)提到炭黑对强度、耐久和耐磨的作用。取料台用深色橡胶和夹持轮。[Habasit NVT-741 数据表](https://tdm.habasit.com/PDS/en-us/Conveyor%20belts/NVT-741-en-us.pdf)提供了深绿、哑光、塑料覆面的实际样本。游戏中把绿面分配给高速直送，颜色和速度的对应是本模组的设计选择。
- [SCHMIDT 装配压机，第 6 页](https://www.schmidttechnology.de/wp-content/uploads/2024/01/SCHMIDT-Presses_en.pdf#page=6)可见浅灰承力机身、深色握柄和独立操作件。游戏压头保留了开口，从侧面能看清下模与坯料，手轮设一圈暗红色轮缘。
- [SCHUNK 对中夹具](https://schunk.com/us/en/workpiece-clamping-technology/manual-clamping-systems/centric-clamping-vises/c/PUB_8521)和 [NERAK 垂直输送机](https://www.nerak-systems.com/hubfs/_%20Brochures/NERAK%20Unit%20Handling%20Conveyors.pdf?hsLang=en#page=12)用于对照夹爪开口、双侧导向和托盘位置。新部件的截面在 [extensions.py](extensions.py)。

## 玩家视角复查

初版的亮色电机、圆脚和重复黄条抢走了工件的注意力。第二版采用灰色机壳，转入第一人称检查时，背景、锭和辊面又容易混在一起。最后一版采用深色导轨、两种连续带面和有区分度的砧面。直线与锯齿铭牌在侧面标出平砧和齿砧。压臂仅在靠近工件处保留窄警示条。

复查用宿主默认的 80° 垂直视角。以 1.77 格高的角色为例，眼睛高度取身高的 0.875 倍。比较了操作侧、斜向几格外、压臂近处和正对整线四处。将侧箱和动力源移到背侧，避免它们挡住两条出口。画面中的原版箱子、墙、地板和工业时代 2 的引擎、锭、板都是预览器调用这些项目自身的绘制代码生成的。

## 网格、UV 与动画

1. [components.py](components.py) 按制造结构写截面。承力壳体放样，侧轨沿折弯截面挤出，手轮使用闭合轮缘与一体辐条，辊筒和轴肩沿车削轮廓旋转。齿砧从单条齿形截面生成。独立运动或独立装配的件保留各自网格。
2. [build.py](build.py) 焊接相邻环的公共顶点，检查每条边的两个相邻面及方向，拒绝零面积和无体积的网格。平面保留实长，圆筒沿弦长展开，锥形过渡按斜高展开成环形扇区。取料台的独立黑带每圈 136 个纹素。绿带使用折返段和直段两种闭合网格，按 128 纹素重复。每加一格，同时延长上行面和回程面，各增加 64 纹素。
3. [surfaces.py](surfaces.py) 排列独立 UV 岛，保留边距。按真实纹素大小画槽口、检修盖、毛面、拉丝、细小磨损及标识。每个运动组件单独做局部遮蔽采样，避免把压头的影子烘进需要移动的工件。带面沿传送方向额外保留一份重复纹理供运行时无缝移动。
4. [export.py](export.py) 逐边比较 UV 长度和真实长度，误差超过 0.1% 就停止导出。报告记录 Blender 网格展开后的最大相对误差。游戏格式再把顶点量化到万分之一格、UV 量化到 16 位。非凸轮廓在导出时用 Blender 的三角剖分，源网格保留四边面和轮廓端盖。
5. [游戏渲染](../WorkshopRenderer.cs) 从模拟状态读取相位、滑块行程、转盘角度和工件位置。Blender 文件的 61 帧演示可用于检查三种装配。实际游戏的速度和行程随驱动、负载和工件改变。

## 连续带与分体轴

- 绿带的两种网格共享织纹与接头标记。相邻直段对齐到同一世界坐标，下面的回程带反向运动。支架保留每格的方向提示，只有起点和终点装回转滚筒。滚筒的接触半径按十二边形弦长计算，每送出两格材料转五圈。
- 联轴座的轴爪、弹性嵌件、变速套和分动壳独立装配。粗黄线跟随各自的转角。离合断开时两侧轴爪分离，白色轴承座保持静止。变速套宽的一端靠近较慢的轴爪。
- [传动演示](Linkage.mp4) 由宿主渲染器拍摄。切到轴侧时注意第二根轴的缝隙和指示灯。下游滑停后，第一根轴的黄线仍在转动。

## 轴线与接口

[联轴座接法对照](Coupling.png) · [引擎带动冲压和鼓风支路](Transmission.mp4)

- 直通、变速和离合使用双轴承座。六向分动换成独立的铸造箱，六组法兰的本地轴线与运行时的六个端口逐一对应。蓝灰色端盖只覆盖空口。主轴穿过方块中心，六个方向使用相同的半格轴头，与创造引擎的蓝色接口对中。输送台用短轴承接入，避开工件通道。
- 直杆与接套使用无漆钢材，靠切面明暗与细微拉丝显示转动。两格之间的夹套由其中一格绘制一次。旋转的五辐飞轮和静止的轴承座分开建模。输出法兰用顶盖箭头及带螺孔的圆盘标明朝向。
- 重新生成接法对照前，先运行普通和 `-Transmission` 两套预览，再运行下方的图册脚本。对照图来自模型在宿主渲染器中的正面和底面视角。

## 墙面与吊装

[双跨车间](Factory.png) · [安装细节](Mounts.png) · [连续镜头](Factory.mp4)

底脚平面仍为模型局部 Y=0，局部正 Z 指向输出端。放置时使用支撑面的法向和机身箭头确定正交坐标系，绕方块中心转动。固定底座、动态接头、指示灯和选取框共用同一组变换。离合断开只分离内部轴爪，外侧轴头仍插在轴承里。

车间预览从三个创造引擎取力。镜头先看全车间，再沿顶梁走到左侧立柱。第 132 帧断开左侧离合，第 222 帧接合。输出的静帧中，118 和 150 使用同一机位。顶梁回路另做断路测试，验证主轴从别的路径继续取力。

## 机械联锁

[探杆、推拉索、刚性连杆、拨叉和挡停器](controls.py)沿用每格 64 纹素的制造展开。对照 [OMRON 滚轮臂结构图](https://www.ia.omron.com/data_pdf/guide/30/limitswitch_appatatus_tg_e_3_1_1-3%28overview%29.pdf)观察支点与随动轮，对照 [Wörner DEL-235 输送挡停机构](https://www.woerner-gmbh.com/en/products/stopper-separating-stops/del-235)观察导向面、伸缩件和固定座。工坊改用机械拉索。深蓝灰用于固定导向件，短橙色套环显示行程，窄黄黑斜纹只留给挡板接触边。

[车间联锁图](Interlock.png)和[同步演示](Interlock.mp4)使用同一组真实模拟状态。第一轮箱口挡住了薄钢板，第二轮把直线末端的等待点移回带内 0.2 格，换到可见轮缘的一侧，并给探杆增加可伸出的机械指示片。整线图采用剖视隐藏顶梁，局部用玩家透视机位复查拨叉间隙与挡板行程。检查连杆端部时要覆盖最远和最近两个位置。

## 动作复验

重建模组包后，在主仓库根目录运行下方命令。沿用[构建与复验](../README.md#构建与复验)中的 `$game`。

```powershell
& ./Addons/OpenWorkshop/Tools/WorkshopPreview/run.ps1 -GameDir $game -Motion
```

[动作预览](../Tools/WorkshopPreview/MotionPreview.cs)会把 54 种构件的定相位图存到 `bin/Preview/Motion`。横推、压板和碎矿各看一整圈的 24 个位置。比较四分之一圈和四分之三圈时的连杆销心，两个止点都对齐仍可能在中程脱节。检查全伸位置的两级套接、冲头最低点与砧面间隙、挡板收起高度和推拉杆两端时，程序按 361 个位置读取导出模型顶点。

[自由装配](assembly.py)的钢架参考 [IsoCNC 方管焊接机架](https://isocnc.com/parts/steel-frames/)。十二根方管围出六个开口，柱端直接接到上下边梁。夹具、起吊头、推盘和转盘各自带跨梁，把力传到两侧边框。未装设备的面保持通透。夹具底座沿局部上轴指向货物。松开时橙色手柄横置，锁住后银色手柄下翻，两片防滑垫内收。锁定状态跟随方块，移出原来的格子后仍显示。装配扳手用开口和环形两端区分于螺丝刀。查看[两种状态和带载机位](../docs/动态结构-P1.png)。

[运动单元](motion_units.py)使用两种轴向的分度盘、裸露的齿条与滑靴、卷筒和带槽滑轮、七层伸缩套筒。[带载机位和局部特写](../docs/动态结构-P2.png)取自宿主预览。检查绳槽时看上下两段钢索的切线，检查齿轮时看节圆与齿条，检查伸缩臂时看各级余量和推盘端面。运动件按实际角度和行程定位，停住时保持原位。

[新机构对照图](Expansion.png)取自上述预览。平台的每张图从宿主移动方块组读取台板位置。另用 361 个角度检查传力杆两端、三种宽度的工件和脱开状态。执行 `python Addons/OpenWorkshop/Tools/WorkshopPreview/sheet.py --parts-only` 可单独更新部件速查与新机构对照图。

用 `-Control -Stills` 复查实际堵料和复位。出料还没离开时，挡停器先阻止取料台取下一件，等工件通过才落下挡板。再用 `-Factory -Stills` 检查单侧脱开、重接和备用传动路径。

## 重建

以下命令从工业时代 2 主仓库根目录运行，使用 Blender 5.0 的后台模式。运行脚本会更新本目录的装配、UV 检查图、验证结果以及 Assets 下的运行时文件。

```powershell
blender -b --factory-startup --python-exit-code 1 -P Addons/OpenWorkshop/Art/build.py
```

按[构建与复验](../README.md#构建与复验)重建模组包并运行普通、`-Motion`、`-LineShaft` 和 `-Transmission` 预览，沿用其中的 `$game`。图册脚本读取预览输出，需要 Pillow 和微软雅黑字体。美术对照图取自普通预览图标、已选定的 [Operator.png](Operator.png) 与 `-Transmission` 的引擎侧视图。更新机位、参考物顺序或操作侧截图时，同步核对[制图脚本](../Tools/WorkshopPreview/style_sheet.py)里的图标编号和引线位置。

```powershell
& ./Addons/OpenWorkshop/Tools/WorkshopPreview/run.ps1 -GameDir $game -Factory
& ./Addons/OpenWorkshop/Tools/WorkshopPreview/run.ps1 -GameDir $game -Control
python Addons/OpenWorkshop/Tools/WorkshopPreview/interlock_sheet.py
python Addons/OpenWorkshop/Tools/WorkshopPreview/sheet.py
python Addons/OpenWorkshop/Tools/WorkshopPreview/style_sheet.py
ffmpeg -y -framerate 30 -i Addons/OpenWorkshop/bin/Preview/Factory/frame-%03d.png -frames:v 336 -c:v libx264 -crf 16 -pix_fmt yuv420p -movflags +faststart Addons/OpenWorkshop/Art/Factory.mp4
ffmpeg -y -framerate 30 -i Addons/OpenWorkshop/bin/Preview/Transmission/frame-%03d.png -frames:v 192 -c:v libx264 -crf 15 -pix_fmt yuv420p -movflags +faststart Addons/OpenWorkshop/Art/Transmission.mp4
ffmpeg -y -framerate 30 -i Addons/OpenWorkshop/bin/Preview/Linkage/frame-%03d.png -frames:v 288 -c:v libx264 -crf 15 -pix_fmt yuv420p -movflags +faststart Addons/OpenWorkshop/Art/Linkage.mp4
ffmpeg -y -framerate 30 -i Addons/OpenWorkshop/bin/Preview/frame-%03d.png -frames:v 288 -c:v libx264 -crf 15 -pix_fmt yuv420p -movflags +faststart Addons/OpenWorkshop/Art/Workshop.mp4
```

[随行设备](mobile.py)的机座和停靠圆盘共用同一高度的联轴键。卸料口采用贴面升降的闸板，开门不越过对接面。钻头用两条螺旋刃，圆锯沿轮缘排齿，平行夹爪共用一条滑轨，耕作器从前方探到下一层土面。用 [P3 运行图](../docs/动态结构-P3.png)对照作业方向。复查 361 个相位时要同时核对接头边界、夹爪余隙、辊隙和最低耕深。

### 载具装配

[载具模型](vehicles.py)用驾驶台橙箭头标出车头。踏步上铺防滑板，检修门开百叶，卧式电机露出散热筋和接线盒。框架用冷灰方管，箱盖用暖灰漆，橙色留给方向、转向轮和尾舵。

[轮毂与轴座](../docs/车轮安装.png)参考 [Blickle 工业驱动轮](https://www.blickle.com/wheels-castors/standard-range/drive-wheels)的钢轮芯和轴孔。轮毂收在胎侧内，转向轮用橙色细环标记。单侧连接只装一套半轴和轴座，夹在两格框架之间才装两套。只有端面或上下框架时，折弯支架绕过胎面接到框架上。车辆启动后，支点由车身上的框架决定。行驶时贴近路边的钢架，车轮外侧仍保持干净。

手摇驱动座的手轮和驱动车轮使用独立网格。转向轮的短轴与轮胎共用竖向转轴，轮胎另外绕横轴滚动。两侧轮胎各自从世界坐标位移取实际滚动距离。轮胎半径、轴心高度和 Blender 展示架中的轮心位置应一致。

对照 [P4 运行图](../docs/动态结构-P4.png)复核轮胎与地面、推进器与框架、浮筒固定带、舵板和螺旋桨。动作预览读取导出顶点，按 361 个角度检查轮胎接地、满舵边界、轮辋与固定支架的最小间隙，以及风扇和推进器叶尖到导管内壁的距离。水面是预览器按实际水格顶面绘制的半透明平面，方便同时观察船底。
