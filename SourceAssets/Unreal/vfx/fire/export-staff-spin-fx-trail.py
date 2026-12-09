import math
from pathlib import Path

import unreal


FPS = 60
SYSTEM = "NS_SlashTrail_Fire_Loop"
SOCKET = "FX_Trail"
ANIMATION = (
    "/Game/SlashTrail_SoftTofu/DemoRoom/ParagonSunWukong/"
    "Characters/Heroes/Wukong/Animations/Emote_StaffSpin"
)

sequence = unreal.load_asset(ANIMATION)
event = next(
    event
    for event in unreal.AnimationLibrary.get_animation_notify_events(sequence)
    if isinstance(state := event.get_editor_property("notify_state_class"),
                  unreal.AnimNotifyState_TimedNiagaraEffect)
    and str(state.get_editor_property("socket_name")) == SOCKET
    and state.get_editor_property("template").get_name() == SYSTEM
)
start = unreal.AnimationLibrary.get_anim_notify_event_trigger_time(event)
duration = unreal.AnimationLibrary.get_anim_notify_event_duration(event)
options = unreal.AnimPoseEvaluationOptions()
first = unreal.AnimPoseExtensions.get_anim_pose_at_time(sequence, start, options)
if SOCKET not in [str(socket) for socket in first.get_socket_names()]:
    raise RuntimeError(f"Socket {SOCKET} was not found on {ANIMATION}")

rows = ["Seconds,Xcm,Ycm,Zcm,Qx,Qy,Qz,Qw"]
for frame in range(math.ceil(duration * FPS) + 1):
    elapsed = min(frame / FPS, duration)
    pose = unreal.AnimPoseExtensions.get_anim_pose_at_time(sequence, start + elapsed, options)
    transform = pose.get_socket_pose(SOCKET, unreal.AnimPoseSpaces.WORLD)
    p, q = transform.translation, transform.rotation
    row = (elapsed, p.x, p.y, p.z, q.x, q.y, q.z, q.w)
    rows.append(",".join(format(value, ".9g") for value in row))

project = Path(__file__).resolve().parents[4]
target = project / "Assets/resources/vfx/fire/staff-spin-fx-trail.csv"
target.write_text("\n".join(rows) + "\n", encoding="ascii")
