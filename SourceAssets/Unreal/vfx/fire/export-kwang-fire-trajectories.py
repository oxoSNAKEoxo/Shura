import math
from pathlib import Path

import unreal


FPS = 60
SYSTEM_FILES = {
    "NS_SlashTrail_Fire": "kwang-fire-slash.csv",
    "NS_Sword_Fire": "kwang-fire-sword.csv",
}
KWANG = "/Game/SlashTrail_SoftTofu/DemoRoom/ParagonKwang/Characters/Heroes/Kwang"
ANIMATION = KWANG + "/Animations/PrimaryAttack_D_Slow_Fire"

sequence = unreal.load_asset(ANIMATION)
mesh = unreal.load_asset(KWANG + "/Meshes/Kwang_GDC")
options = unreal.AnimPoseEvaluationOptions(optional_skeletal_mesh=mesh)
target = Path(__file__).resolve().parents[4] / "Assets/resources/vfx/fire"
exported = set()


def attachment(pose, socket):
    world = unreal.AnimPoseSpaces.WORLD
    sockets = {str(item) for item in pose.get_socket_names()}
    if str(socket) in sockets:
        return pose.get_socket_pose(socket, world)
    if str(socket) in {str(item) for item in pose.get_bone_names()}:
        return pose.get_bone_pose(socket, world)
    if not {"FX_weapon_base", "FX_weapon_tip"} <= sockets:
        raise RuntimeError(f"No blade attachment available on {ANIMATION}")

    base = pose.get_socket_pose("FX_weapon_base", world)
    tip = pose.get_socket_pose("FX_weapon_tip", world)
    axis = tip.translation - base.translation
    side = base.transform_direction(unreal.Vector(1, 0, 0))
    rotation = unreal.MathLibrary.make_rot_from_zx(axis, side)
    return unreal.Transform(location=(base.translation + tip.translation) * 0.5, rotation=rotation)


for event in unreal.AnimationLibrary.get_animation_notify_events(sequence):
    state = event.get_editor_property("notify_state_class")
    if not isinstance(state, unreal.AnimNotifyState_TimedNiagaraEffect):
        continue
    template = state.get_editor_property("template")
    if not template or template.get_name() not in SYSTEM_FILES:
        continue
    name = template.get_name()
    start = unreal.AnimationLibrary.get_anim_notify_event_trigger_time(event)
    duration = unreal.AnimationLibrary.get_anim_notify_event_duration(event)
    socket = state.get_editor_property("socket_name")
    offset = state.get_editor_property("location_offset")
    rotation = state.get_editor_property("rotation_offset")
    first = unreal.AnimPoseExtensions.get_anim_pose_at_time(sequence, start, options)
    names = {str(item) for item in first.get_socket_names()} | {str(item) for item in first.get_bone_names()}
    if str(socket) not in names:
        unreal.log_warning(f"{name}: {socket} missing, reconstructing the blade transform from FX_weapon_base and FX_weapon_tip")

    rows = ["Seconds,Xcm,Ycm,Zcm,Qx,Qy,Qz,Qw"]
    relative = unreal.Transform(location=offset, rotation=rotation)
    for frame in range(math.ceil(duration * FPS) + 1):
        elapsed = min(frame / FPS, duration)
        pose = unreal.AnimPoseExtensions.get_anim_pose_at_time(sequence, start + elapsed, options)
        attached = attachment(pose, socket)
        transform = relative.multiply(attached)
        p, q = transform.translation, transform.rotation
        values = (elapsed, p.x, p.y, p.z, q.x, q.y, q.z, q.w)
        rows.append(",".join(format(value, ".9g") for value in values))

    (target / SYSTEM_FILES[name]).write_text("\n".join(rows) + "\n", encoding="ascii")
    exported.add(name)

if exported != set(SYSTEM_FILES):
    raise RuntimeError(f"Missing Niagara notifies: {set(SYSTEM_FILES) - exported}")
