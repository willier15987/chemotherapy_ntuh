# /// script
# requires-python = ">=3.9"
# dependencies = [
#     "python-pptx",
# ]
# ///
import collections
import collections.abc
from pptx import Presentation
from pptx.util import Inches, Pt

prs = Presentation()

# Slide 1
slide_layout = prs.slide_layouts[1] # Title and Content
slide = prs.slides.add_slide(slide_layout)
title = slide.shapes.title
content = slide.placeholders[1]

title.text = "AI 驅動 3D 角色資產製作流程 — 髮帽模型處理"

tf = content.text_frame
tf.text = "全自動高轉低模暨法線貼圖烘焙"
p = tf.add_paragraph()
p.text = "⚡ 核心亮點"
p.level = 0
p = tf.add_paragraph()
p.text = "無縫串接：透過 MCP 技術，使 Claude AI (sonnet-4.6) 與 Blender 5.1 進行直接通訊。"
p.level = 1
p = tf.add_paragraph()
p.text = "零人工干預：AI 自主規劃步驟、下達指令，並即時診斷修復錯誤（如缺少 UV 圖層）。"
p.level = 1

p = tf.add_paragraph()
p.text = "🛠️ 核心工作流 (四步驟)"
p.level = 0
p = tf.add_paragraph()
p.text = "1. 環境診斷與備份：自動識別 PM3D_髮帽 屬性並保留高模本體。"
p.level = 1
p = tf.add_paragraph()
p.text = "2. 效能級低模減面：動態執行中度減面操作，完美符合遊戲引擎效能限制。"
p.level = 1
p = tf.add_paragraph()
p.text = "3. 錯誤修復與 UV 展開：AI 主動發現原模型無 UV 資料，並即時補上 Smart UV 展開。"
p.level = 1
p = tf.add_paragraph()
p.text = "4. 法線貼圖烘焙 (Bake)：自動建立烘焙環境與材質，精準投射高模幾何細節。"
p.level = 1

# Slide 2
slide_layout = prs.slide_layouts[1] # Title and Content
slide = prs.slides.add_slide(slide_layout)
title = slide.shapes.title
content = slide.placeholders[1]

title.text = "執行成果與資產交付自動化總結"

tf = content.text_frame
p = tf.paragraphs[0]
p.text = "📊 模型優化成效"
p.level = 0
p = tf.add_paragraph()
p.text = "高模原始面數：34,064 Faces (17,034 Vertices)"
p.level = 1
p = tf.add_paragraph()
p.text = "低模最佳化後面數：8,516 Faces (4,260 Vertices)"
p.level = 1
p = tf.add_paragraph()
p.text = "效能優化幅度：減面高達約 75%，保持視覺不縮水。"
p.level = 1

p = tf.add_paragraph()
p.text = "📦 最終交付資產清單"
p.level = 0
p = tf.add_paragraph()
p.text = "✅ PM3D_髮帽_LOW (符合遊戲效能規格之低模)"
p.level = 1
p = tf.add_paragraph()
p.text = "✅ 2048 × 2048 Normal Map (髮帽_NormalMap.png，保留逼真皺褶細節)"
p.level = 1
p = tf.add_paragraph()
p.text = "✅ PM3D_髮帽 (結構完整的原始高模備檔)"
p.level = 1

p = tf.add_paragraph()
p.text = "💡 總結與價值"
p.level = 0
p = tf.add_paragraph()
p.text = "成功實現 AI 自動化技術於 3D 美術產線的應用。"
p.level = 1
p = tf.add_paragraph()
p.text = "AI 展現了超越指令執行的價值，具備主動診斷修復能力，大幅縮減人工瑣碎工時。"
p.level = 1

import os

# Create title slide
title_slide_layout = prs.slide_layouts[0]
slide = prs.slides.add_slide(title_slide_layout)
title = slide.shapes.title
subtitle = slide.placeholders[1]
title.text = "AI 輔助 3D 建模工作報告"
subtitle.text = "AI 驅動的 3D 角色資產製作流程 — 髮帽模型高轉低暨法線貼圖烘焙"

# Reorder title slide to index 0
xml_slides = prs.slides._sldIdLst
slides = list(xml_slides)
xml_slides.remove(slides[-1])
xml_slides.insert(0, slides[-1])

if os.path.exists('scene_render.png'):
    try:
        slide1 = prs.slides[1] # Now index 1 because title is 0
        slide1.shapes.add_picture('scene_render.png', Inches(6), Inches(1), width=Inches(3.5))
    except Exception as e:
        pass
if os.path.exists('髮帽_NormalMap.png'):
    try:
        slide2 = prs.slides[2] # Index 2
        slide2.shapes.add_picture('髮帽_NormalMap.png', Inches(6), Inches(3.5), width=Inches(3))
    except Exception as e:
        pass

prs.save("AI輔助工作報告_髮帽模型流程.pptx")
print("PowerPoint file generated successfully!")
