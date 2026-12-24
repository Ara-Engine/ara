"""Three ways to run the same maps: Unreal's scalability "High" and "Epic" with Lumen's software rays, and "Epic" with rays from the hardware."""
GROUPS = "ViewDistance AntiAliasing Shadow GlobalIllumination Reflection PostProcess Texture Effects Foliage Shading".split()
def cvars(way):
    level = 2 if way == "high" else 3; hard = 1 if way == "epicrt" else 0
    return {f"sg.{g}Quality": level for g in GROUPS} | {"r.ScreenPercentage": 100, "r.Lumen.HardwareRayTracing": hard, "r.DynamicRes.OperationMode": 0, "r.MotionBlurQuality": 0, "r.VSync": 0, "t.MaxFPS": 0}
