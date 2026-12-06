白色多环水波扩散动画 RGBA 序列帧

灰度版归档在此处。游戏使用的白色版位于 BBT_STR/images/danmaku/vfx/ripple_rgba_frames/rgba_white_alpha/。

源文件为本次上传的白色多环水波扩散动画.gif。
每套 9 帧，557 × 313 像素，8 位 RGBA PNG。
按 frame_0001.png 至 frame_0009.png 播放。
每帧 120 ms，约 8.333333 fps，一轮 1080 ms，源动画无限循环。
PNG 自身不保存播放时长，请由程序按 manifest.json 控制播放。

rgba_grayscale 文件夹
将源 RGB 转为灰度，R=G=B，逐像素保留解码后的原始 alpha。
这套用于保留源动画的灰度外观与真实透明区域。

rgba_white_alpha 文件夹
纯白 RGB=(255,255,255)，将灰度亮度乘以源 alpha 作为输出 alpha。
公式 A_out=round(A_source × L / 255)，L≈0.299R+0.587G+0.114B。
可通过程序乘以目标颜色着色，使用 straight alpha 混合。
该透明度由亮度转换得到，原 GIF 没有保存可供恢复的连续 alpha。
在黑底上合成时，与灰度版的可见亮度一致。

源文件限制
源 GIF 自带透明索引，解码后 alpha 只有 0 和 255 两档。
灰色预览背景对应透明区域，导出时使用源透明信息屏蔽。
可见区域内的灰色雾状部分属于源图内容，亮度转 alpha 后仍会存在。
第 9 帧完全透明，已保留。源边缘缺口、裁切及循环跳变也会保留。
两套均未补画光环或插帧。白色版使用源亮度转换，无法恢复导出 GIF 前已丢失的细节。
详细帧顺序、时间及源文件校验值见 manifest.json。
