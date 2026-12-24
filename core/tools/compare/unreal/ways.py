"""Four ways to run the same maps: Unreal's scalability "High" and "Epic", each with Lumen's software rays and with rays from the hardware (names that end in rt)."""
WAYS = ("high", "highrt", "epic", "epicrt")
GROUPS = "ViewDistance AntiAliasing Shadow GlobalIllumination Reflection PostProcess Texture Effects Foliage Shading".split()
def cvars(way):
    level = 2 if way.startswith("high") else 3; hard = int(way.endswith("rt"))
    return {f"sg.{g}Quality": level for g in GROUPS} | {"r.ScreenPercentage": 100, "r.Lumen.HardwareRayTracing": hard, "r.DynamicRes.OperationMode": 0, "r.MotionBlurQuality": 0, "r.VSync": 0, "t.MaxFPS": 0}
