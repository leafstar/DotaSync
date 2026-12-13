<p align="center">
  <img src="docs/icon.png" width="88" alt="">
</p>

<h1 align="center">Dota 设置同步</h1>

<p align="center">
  把一套 Dota 2 设置存成「标准」，朋友借号改乱的键位，一键恢复。<br>
  <a href="https://github.com/leafstar/DotaSync/releases/latest/download/DotaSync.zip"><b>下载 DotaSync.zip</b></a>
  · Windows 10 / 11 · 解压即用
</p>

<p align="center">
  <img src="docs/screenshot-diff.png" width="860" alt="借给朋友玩过的号：列出和标准不一样的 8 处">
</p>

## 能做什么

- **自动找到账号**：读取电脑上的 Steam，列出在这台电脑上玩过 Dota 2 的所有号，不用任何设置。
- **逐项对比**：每个号和标准哪里不一样，按热键、按键绑定、游戏设置、编队、英雄网格分组列出：这个号现在是什么，标准是什么。
- **两个方向**：
  - 朋友改的 → 勾上，点 **恢复成标准**，这个号的这几项改回来；
  - 你自己有意改的 → 勾上，点 **设为标准**，以后恢复就用新的。
- **整号同步**：把小号整个恢复成标准，几个号用同一套键位和设置。

<p align="center">
  <img src="docs/screenshot-alt.png" width="860" alt="设置不一样的小号：差异按分组列出，可以整组勾选">
</p>

## 安全

- 每次改动前，先把要改的文件备份到 `存档\历史`，点 **撤销上一步** 随时放回去。不会直接删除文件，要移走的都进回收站。
- Dota 2 正在用哪个号运行，就不改那个号（游戏退出时会把设置写回去，盖掉改动）；其他号照常可以处理。
- 只读写 Steam `userdata` 里 Dota 2 的设置文件。不碰游戏本体，不联网，不需要管理员权限。
- 游戏自己会变的东西不比较，也不会被改：昵称、新手引导和各种“看过了”的记录、活动开关、次数统计等。

## 使用

1. 下载 [DotaSync.zip](https://github.com/leafstar/DotaSync/releases/latest/download/DotaSync.zip)，**解压后**运行 `DotaSync.exe`。
   程序没有数字签名，Windows 可能提示「已保护你的电脑」：点「更多信息」→「仍要运行」。
2. 第一次打开：在左边选中设置正确的那个号，点右上角 **把选中的号整个存为标准**。
3. 以后：打开 → 选号 → 看差异 → 恢复成标准，或者设为标准。

**几种情况**

- 朋友在**别的电脑**上玩过你的号：先在这台电脑上启动一次 Dota，让 Steam 把改动同步下来，退出游戏后再恢复。
- 恢复后第一次启动 Dota：Steam 会把改好的设置上传到云端。如果提示云存档冲突，选「本地」。
- 个别项目恢复后会被游戏改回去，比如这个号没有的聊天轮盘语音。这类差异取消勾选、不用管就行。

## 管哪些设置

| 分组 | 文件（在 `Steam\userdata\<账号>\570\` 下） | 对比方式 |
|---|---|---|
| 热键（含物品施法方式、英雄单独设置） | `remote\cfg\dotakeys_personal.lst` | 逐项 |
| 按键绑定 | `remote\user_keys.vcfg`，以及 `local\cfg` 里的两份副本 | 逐项 |
| 游戏设置 | `remote\user_convars.vcfg`，以及 `local\cfg` 里的两份副本 | 逐项 |
| 编队 | `remote\scripts\control_groups.txt` | 整个文件 |
| 英雄网格 | `remote\cfg\hero_grid_config.json` | 整个文件 |

同一份设置的几个副本一起写，保持一致，每个文件保留自己的换行格式；没有改动的文件，读进来再写回去和原来一字不差。

## 从源码编译

不需要 Visual Studio，用 Windows 自带的 .NET Framework 编译器：

```bat
build.bat          :: 生成 DotaSync.exe
build.bat test     :: 生成自检程序 DotaSyncTest.exe 和 DotaSyncUiTest.exe
```

自检程序只读取真实账号（检查原样读写一字不差），所有写入都在复制出来的临时文件夹里进行：

```bat
DotaSyncTest.exe   <一个空的临时文件夹>
DotaSyncUiTest.exe <另一个空的临时文件夹>
```

## 说明

本工具与 Valve 无关。Dota 2 和 Steam 是 Valve Corporation 的商标。
