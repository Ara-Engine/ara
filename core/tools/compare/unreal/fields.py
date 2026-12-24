"""Lumen's software rays need the distance field and the cards of every mesh. The editor builds them beside its own work and drops what is left when it closes, so this keeps it open
until it has nothing more to compute. UnrealEditor-Cmd.exe Hall.uproject -ExecutePythonScript=fields.py"""
import unreal as u, time, os
here = os.path.dirname(os.path.abspath(__file__)); u.EditorPythonScripting.set_keep_python_script_alive(True); start = time.time(); state = dict(at=start, cpu=time.process_time(), calm=0, most=0)
u.get_editor_subsystem(u.LevelEditorSubsystem).load_level("/Game/Maps/day_hall")
meshes = [m for m in (u.EditorAssetLibrary.load_asset(p) for p in u.EditorAssetLibrary.list_assets("/Game", True)) if isinstance(m, u.StaticMesh)]
def sizes():  # what the engine itself says about every mesh: its size in centimetres and the bytes of its distance field
    for m in meshes: b = m.get_bounds().box_extent * 2; yield m.get_name(), f"{b.x:.0f} x {b.y:.0f} x {b.z:.0f} cm", int(u.EditorAssetLibrary.find_asset_data(m.get_path_name()).get_tag_value("DistanceFieldSize") or 0)
def tick(_):
    now = time.time()
    if now - state["at"] < 5: return
    busy = (time.process_time() - state["cpu"]) / (now - state["at"]); state.update(at=now, cpu=time.process_time(), most=max(state["most"], busy)); state["calm"] = state["calm"] + 1 if busy < 2 else 0; print(f"HALL fields {now - start:.0f} s, {busy:.1f} cores busy")
    if now - start > 60 and state["calm"] >= 8 or now - start > 1500: open(f"{here}/fields.txt", "w").write("\n".join(f"{n} {s} field {b}" for n, s, b in sizes()) + f"\nmeshes {len(meshes)}, without a field {sum(b == 0 for _, _, b in sizes())}; {state} {now - start:.0f} s\n"); u.unregister_slate_post_tick_callback(handle); u.SystemLibrary.quit_editor()
handle = u.register_slate_post_tick_callback(tick)
