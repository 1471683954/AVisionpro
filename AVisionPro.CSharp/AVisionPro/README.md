# AVisionPro

AVisionPro 是与 AVision 平级的独立视觉监控客户端，通过 TCP 与视觉平台通讯，读取并显示输出变量图像（默认 `img1`）。

## 功能

- 连接配置（主机、端口，默认 `127.0.0.1:8888`）
- 连接 / 断开
- `read_var` 读取图像变量并显示
- 手动刷新与自动轮询
- 通讯日志
- 心跳保活与自动重连（VisionClient 内置）

## 通讯协议

参照视觉平台通讯文档，使用 JSON over TCP：

- 默认端口：8888（窗口 ID 为 1）
- 读取图像示例：

```json
{
  "command": "read_var",
  "request_id": "req_xxx",
  "params": {
    "var_name": "img1"
  }
}
```

## 编译

```bash
cd /home/YM/桌面/psx/AVisionPro
qmake
make
```

## 运行

```bash
cd /home/YM/桌面/psx/AVisionPro
./AVisionPro
```

## 项目结构

```
AVisionPro/
├── AVisionPro.pro
├── main.cpp
├── mainwindow.ui
├── mainwindow.h
├── mainwindow.cpp
├── VisionClient/
│   ├── VisionClient.h
│   └── VisionClient.cpp
└── README.md
```

## 与 AVision 的区别

| 项目 | AVision | AVisionPro |
|------|---------|------------|
| 定位 | 完整视觉应用（PLC、串口、OpenCV 等） | 轻量图像监控客户端 |
| 依赖 | OpenCV、Snap7、多模块 | 仅 Qt（core/gui/widgets/network） |
| 功能 | 全功能视觉处理与设备集成 | TCP 连接、read_var 图像显示、轮询、日志 |
| 编译 | 需 OpenCV 与 Snap7 库 | `qmake && make` 即可 |
