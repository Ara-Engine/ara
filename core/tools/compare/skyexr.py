import bpy, os
here = os.path.dirname(os.path.abspath(__file__)); i = bpy.data.images.load(f"{here}/sky.hdr"); s = bpy.context.scene.render.image_settings; s.file_format = "OPEN_EXR"; s.color_depth = "16"; s.color_mode = "RGB"; i.save_render(f"{here}/unreal/sky.exr"); print(os.path.getsize(f"{here}/unreal/sky.exr"))
