"""Lumen's software rays need the distance field and the cards of every mesh. The editor builds them beside its own work and drops what is left when it closes, so this keeps it open
until it has nothing more to compute. UnrealEditor-Cmd.exe Hall.uproject -ExecutePythonScript=fields.py"""
import unreal as u, time, os
here = os.path.dirname(os.path.abspath(__file__)); u.EditorPythonScripting.set_keep_python_script_alive(True); start = time.time(); state = dict(at=start, cpu=time.process_time(), calm=0, most=0)
u.get_editor_subsystem(u.LevelEditorSubsystem).load_level("/Game/Maps/day_hall")
for path in u.EditorAssetLibrary.list_assets("/Game", True):
    if isinstance(u.EditorAssetLibrary.find_asset_data(path).get_asset(), u.StaticMesh): state["meshes"] = state.get("meshes", 0) + 1
def tick(_):
    now = time.time()
    if now - state["at"] < 5: return
    busy = (time.process_time() - state["cpu"]) / (now - state["at"]); state.update(at=now, cpu=time.process_time(), most=max(state["most"], busy)); state["calm"] = state["calm"] + 1 if busy < 2 else 0; print(f"HALL fields {now - start:.0f} s, {busy:.1f} cores busy")
    if now - start > 60 and state["calm"] >= 8 or now - start > 1500: open(f"{here}/fields.txt", "w").write(f"{state} {now - start:.0f} s\n"); u.unregister_slate_post_tick_callback(handle); u.SystemLibrary.quit_editor()
handle = u.register_slate_post_tick_callback(tick)
