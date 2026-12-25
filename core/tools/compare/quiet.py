"""Waits until nobody else uses the graphics card. A load of 50 % at 300 MHz is next to nothing, so it counts the load times the clock."""
import subprocess, time
def load():
    use, clock, most = map(int, subprocess.run(["nvidia-smi", "--query-gpu=utilization.gpu,clocks.gr,clocks.max.gr", "--format=csv,noheader,nounits"], capture_output=True, text=True).stdout.split("\n")[0].split(","))
    return use * clock / most
def wait(minutes=20):
    calm, end = 0, time.time() + minutes * 60
    while calm < 3 and time.time() < end: calm = calm + 1 if load() < 12 else 0; time.sleep(.4 if calm else 3)
    return calm == 3
