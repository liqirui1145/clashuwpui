# 第三方组件、许可与 AI 辅助声明

## 1. mihomo（MetaCubeX/mihomo）v1.19.36

- 用途：随包分发的代理内核可执行文件 `mihomo.exe`（未修改的官方 `windows-amd64-compatible` 构建）。
- 上游：<https://github.com/MetaCubeX/mihomo>
- 对应源码：<https://github.com/MetaCubeX/mihomo/tree/v1.19.36>
- 许可证：**GNU General Public License v3.0（GPL-3.0）**。许可全文见本仓库根目录 `LICENSE`（即 v1.19.36 tag 的 `LICENSE`，35,149 字节，SHA-256 `3972DC9744F6499F0F9B2DBF76696F2AE7AD8AF9B23DDE66D6AF86C9DFB36986`）。
- 上游 README 在 GPL-3.0 之外另有一句名称要求：**非 MetaCubeX 关联的下游项目名称不得包含 “mihomo”**。本项目名为 **ClashUwpUI**，仓库名 **clashuwpui**，不含该词，符合要求。

### 关于上游仓库默认分支的许可证异常

核查时发现：
- `MetaCubeX/mihomo` 仓库默认分支 `main` 的根目录 `LICENSE` 当前是一份与本项目无关的 MIT 文本（“Copyright 2023 KT”），GitHub 的 license API 也因此将其识别为 MIT；
- 实际随包分发的发布版 **v1.19.36**（以及此前多个 Alpha/发布 tag）中，`LICENSE` 为 **GNU GPL v3** 全文（35149 字节），README 也写明 “This software is released under the GPL-3.0 license.”。

本项目只随包分发官方 release tag **v1.19.36** 的二进制，因此按发布 tag 的 GPL-3.0 许可合规处理。建议同时保留本说明以便审计。对应源码可从上面的 tag 链接获取；本项目未修改 mihomo 二进制。

## 2. Wintun（WireGuard LLC）0.14.1

- 文件：`wintun.dll`（amd64），来自官方 <https://www.wintun.net/builds/wintun-0.14.1.zip>。
- 许可证：WireGuard LLC 的 **Prebuilt Binaries License**。许可原文随包分发：
  - `backend/payload/wintun.LICENSE.txt`（源码仓库）
  - `src/ClashUwpUI/Backend/wintun.LICENSE.txt`（打包内容 `Backend\wintun.LICENSE.txt`）
- 本项目未修改 `wintun.dll`。

## 3. ClashUwpUI 本身

- Copyright (C) 2026 liqirui1145 and contributors
- 许可证：**GNU General Public License v3.0**（见根目录 `LICENSE`）。
- 选择 GPL-3.0 的原因：
  1. 随包分发 GPL-3.0 的 mihomo 内核，整体项目采用同一许可可确保分发、修改与再分发条款清晰、完全兼容；
  2. 与本项目所依赖的开源生态一致，保证衍生作品保持开源；
  3. DeepSeek 用户协议第 4.2 条确认服务输出的权利归用户所有，并允许用于衍生产品开发，因此维护者有权将本项目（含 AI 辅助生成部分）按 GPL-3.0 发布。

## 4. 关于 DeepSeek 用户协议（AI 辅助生成声明）

本项目开发过程中使用了 DeepSeek 的 AI 编程助手。核查的协议为《DeepSeek 用户协议》（更新/生效日期 2025-09-05，来源 <https://cdn.deepseek.com/policies/zh-CN/deepseek-terms-of-use.html>）：

- **第 4.2 条**：用户保留输入中的权利；服务输出的内容的任何权利、所有权和利益归属于用户；用户可将输入与输出用于个人使用、学术研究、衍生产品开发等广泛场景。→ 维护者可将本项目代码与文档按 GPL-3.0 对外发布。
- **第 3.1 条**：对外发布或传播服务生成的输出时，应主动核查内容真实性/准确性，并以显著方式标明该内容系由人工智能生成，同时不得发布违反使用规范的输出。→ **本声明即为该标注**：本项目部分源代码、文档与界面由 AI（DeepSeek）辅助生成，并经维护者审查、修改、构建与测试；使用者应自行评估其适用性。
- **第 6.2 条**：未经许可不得使用 DeepSeek 的商标、Logo、商号等品牌标识。→ 本项目与 DeepSeek 无关联、未获其背书，未使用其任何商标或标识；文档中提及 DeepSeek 仅用于说明 AI 辅助工具与协议依据。

## 5. 参考

- DeepSeek 用户协议：<https://cdn.deepseek.com/policies/zh-CN/deepseek-terms-of-use.html>
- mihomo v1.19.36：<https://github.com/MetaCubeX/mihomo/tree/v1.19.36>
- GNU GPL v3：<https://www.gnu.org/licenses/gpl-3.0.html>
- Wintun：<https://www.wintun.net/>
