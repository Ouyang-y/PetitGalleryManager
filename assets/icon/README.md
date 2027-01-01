# PetitGalleryManager 图标

## 设计：月夜相册

- 照片：雪夜露台上的聚会，按原比例居中铺满略微倾斜的宽幅拍立得。
- 背景：深靛蓝/青蓝夜色、暖色月牙、星点、流星和柔光。
- 相册元素：奶油色拍立得相框、厚底边和底部小星章。
- 颜色：夜空 `#0D112C`–`#0F4C56`、暖月 `#FFF7DC`–`#F2AC46`、照片边框 `#FFF9EB`、星星金黄 `#EEB148`。

## 文件

- `output/PetitGalleryManager_icon.ico`
  多尺寸图标：16 / 20 / 24 / 32 / 40 / 48 / 64 / 128 / 256。
- `output/PetitGalleryManager_icon_1024.png`
  1024×1024 透明圆角 PNG。
- `output/PetitGalleryManager_icon_preview.png`
  浅色/深色背景及多尺寸预览图。
- `output/sizes/`
  512 / 256 / 128 / 64 / 48 / 32 / 24 / 16 的单尺寸 PNG。
- `reference/concept-key-art.png`
  相框内使用的雪夜游戏截图。
- `generate_icon.py`
  图标生成脚本。

生成命令：

```powershell
python assets/icon/generate_icon.py
```

重新生成后，将 `output/PetitGalleryManager_icon.ico` 覆盖为 `src/GalleryAssistant/app.ico`，再重新构建程序。

## 状态

- 已作为 PetitGalleryManager 的应用图标。
- 图标仅作为外观资源使用，不涉及图库管理逻辑。
