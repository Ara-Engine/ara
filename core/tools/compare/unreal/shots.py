"""All views in both lights as linear EXR through the movie renderer, for one way of ways.py (WAY in the environment). Writes OUT/<light>-<view>-unreal-<way>.exr
   To look into one picture: ONLY=day_hall MORE="ShowFlag.VisualizeGlobalDistanceField=1" NAME=field"""
import unreal as u, os, sys
here = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, here); from ways import cvars
way, out = os.environ["WAY"], os.environ["OUT"]; only, more, name = (os.environ.get(k, "") for k in ("ONLY", "MORE", "NAME")); u.EditorPythonScripting.set_keep_python_script_alive(True); tools = u.AssetToolsHelpers.get_asset_tools()
queue = u.get_editor_subsystem(u.MoviePipelineQueueSubsystem).get_queue(); queue.delete_all_jobs()
for light in ("day", "night"):
    for view in ("hall", "statue", "table", "court", "lion"):
        if not f"{light}_{view}".startswith(only): continue
        path = f"/Game/Shots/{light}_{view}"; u.get_editor_subsystem(u.LevelEditorSubsystem).load_level(f"/Game/Maps/{light}_{view}")
        camera = next(a for a in u.get_editor_subsystem(u.EditorActorSubsystem).get_all_level_actors() if a.get_actor_label() == f"view_{view}")
        if u.EditorAssetLibrary.does_asset_exist(path): u.EditorAssetLibrary.delete_asset(path)
        s = tools.create_asset(f"{light}_{view}", "/Game/Shots", u.LevelSequence, u.LevelSequenceFactoryNew()); s.set_display_rate(u.FrameRate(60, 1)); s.set_playback_start(0); s.set_playback_end(1)
        b = s.add_possessable(camera); cut = s.add_track(u.MovieSceneCameraCutTrack).add_section(); cut.set_range(0, 1); i = u.MovieSceneObjectBindingID(); i.set_editor_property("guid", b.get_id()); cut.set_camera_binding_id(i); u.EditorAssetLibrary.save_asset(path)
        job = queue.allocate_new_job(u.MoviePipelineExecutorJob); job.job_name = f"{light}_{view}"; job.map = u.SoftObjectPath(f"/Game/Maps/{light}_{view}"); job.sequence = u.SoftObjectPath(path); c = job.get_configuration()
        o = c.find_or_add_setting_by_class(u.MoviePipelineOutputSetting); o.output_directory = u.DirectoryPath(out); o.file_name_format = f"{light}-{view}-unreal-{name or way}"; o.output_resolution = u.IntPoint(1280, 720)
        c.find_or_add_setting_by_class(u.MoviePipelineDeferredPassBase); c.find_or_add_setting_by_class(u.MoviePipelineImageSequenceOutput_EXR); c.find_or_add_setting_by_class(u.MoviePipelineColorSetting).disable_tone_curve = True
        a = c.find_or_add_setting_by_class(u.MoviePipelineAntiAliasingSetting); a.spatial_sample_count = a.temporal_sample_count = 1; a.engine_warm_up_count = 200; a.render_warm_up_count = 32; a.render_warm_up_frames = True
        v = c.find_or_add_setting_by_class(u.MoviePipelineConsoleVariableSetting)
        for k, x in (cvars(way) | dict(p.split("=") for p in more.split(";") if p)).items(): v.add_or_update_console_variable(k, float(x))
def finished(_, ok): open(f"{out}/unreal-{name or way}.txt", "w").write(f"{ok}\n"); u.SystemLibrary.quit_editor()
run = u.MoviePipelinePIEExecutor(); run.on_executor_finished_delegate.add_callable_unique(finished); u.get_editor_subsystem(u.MoviePipelineQueueSubsystem).render_queue_with_executor_instance(run)
