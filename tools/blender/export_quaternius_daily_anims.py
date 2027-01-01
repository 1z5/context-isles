#!/usr/bin/env python3
"""
Extract curated Quaternius Universal Animation Library 1 & 2 daily-life clips
into standalone Armature-only FBX files ready for Unity Humanoid import.
Licensed under the MIT License (ContextIsles tooling script; exported clips retain CC0 1.0).

Usage:
    blender --background --python tools/blender/export_quaternius_daily_anims.py -- \
        --ual1 assets_staging/downloads/quaternius_ual/UAL1.glb \
        --ual2 assets_staging/downloads/quaternius_ual/UAL2.glb \
        --out-dir unity/Assets/AssetsFree/ThirdParty/Quaternius/Animations
"""

import argparse
import os
import sys
import bpy


UAL1_CLIPS = [
    ("Idle_Loop", "UAL_Idle_Loop.fbx"),
    ("Walk_Loop", "UAL_Walk_Loop.fbx"),
    ("Walk_Formal_Loop", "UAL_Walk_Formal_Loop.fbx"),
    ("Idle_LookAround_Loop", "UAL_Idle_LookAround_Loop.fbx"),
    ("Idle_Talking_Loop", "UAL_Idle_Talking_Loop.fbx"),
    ("Sitting_Idle_Loop", "UAL_Sitting_Idle_Loop.fbx"),
    ("Sitting_Nodding_Loop", "UAL_Sitting_Nodding_Loop.fbx"),
    ("Sitting_Talking_Loop", "UAL_Sitting_Talking_Loop.fbx"),
    ("Turn90_L", "UAL_Turn90_L.fbx"),
    ("Turn90_R", "UAL_Turn90_R.fbx"),
]

UAL2_CLIPS = [
    ("Idle_Rail_Loop", "UAL_Idle_Rail_Loop.fbx"),
    ("Idle_Rail_Call", "UAL_Idle_Rail_Call.fbx"),
    ("Idle_FoldArms_Loop", "UAL_Idle_FoldArms_Loop.fbx"),
    ("Surprise", "UAL_Surprise.fbx"),
    ("Yes", "UAL_Yes.fbx"),
]

PROBE_BONES = ("pelvis", "upperarm_l", "thigh_l", "spine_02", "Head")


def parse_args() -> argparse.Namespace:
    argv = sys.argv
    if "--" in argv:
        argv = argv[argv.index("--") + 1 :]
    else:
        argv = []
    parser = argparse.ArgumentParser(description="Export curated UAL daily animations to FBX.")
    parser.add_argument("--ual1", required=True, help="Path to UAL1.glb")
    parser.add_argument("--ual2", required=True, help="Path to UAL2.glb")
    parser.add_argument("--out-dir", required=True, help="Output directory for FBX clips.")
    return parser.parse_args(argv)


def bind_action_with_slot(arm, act) -> None:
    if arm.animation_data is None:
        arm.animation_data_create()
    # Clear existing NLA tracks so bake exports only the active action.
    while len(arm.animation_data.nla_tracks) > 0:
        arm.animation_data.nla_tracks.remove(arm.animation_data.nla_tracks[0])

    arm.animation_data.action = act
    if hasattr(act, "slots") and len(act.slots) > 0:
        chosen = None
        for slot in act.slots:
            if getattr(slot, "target_id_type", None) == "OBJECT":
                chosen = slot
                break
        if chosen is None:
            chosen = act.slots[0]
        if hasattr(arm.animation_data, "action_slot"):
            arm.animation_data.action_slot = chosen


def sample_bone_delta(scene, arm, frame_start: int, frame_end: int) -> float:
    frame_mid = int(round((frame_start + frame_end) * 0.5))
    frame_q = int(round(frame_start + (frame_end - frame_start) * 0.25))

    def snapshot(frame: int):
        scene.frame_set(frame)
        bpy.context.view_layer.update()
        mats = {}
        for name in PROBE_BONES:
            pb = arm.pose.bones.get(name)
            if pb is not None:
                mats[name] = pb.matrix.copy()
        return mats

    m0 = snapshot(frame_start)
    m_mid = snapshot(frame_mid)
    m_q = snapshot(frame_q)

    max_delta = 0.0
    for name in PROBE_BONES:
        if name not in m0:
            continue
        for other in (m_mid, m_q):
            a = m0[name]
            b = other[name]
            d = sum(abs(a[r][c] - b[r][c]) for r in range(4) for c in range(4))
            if d > max_delta:
                max_delta = d
    return max_delta


def export_clip_from_glb(glb_path: str, action_name: str, out_fbx_path: str) -> None:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=glb_path)

    arm = None
    for obj in bpy.data.objects:
        if obj.type == "ARMATURE":
            arm = obj
            break
    if arm is None:
        raise RuntimeError(f"No armature found in {glb_path}")

    act = bpy.data.actions.get(action_name)
    if act is None:
        raise RuntimeError(f"Action '{action_name}' not found in {glb_path}")

    # Remove all unrelated actions to keep the exported FBX strictly single-take.
    for other_act in list(bpy.data.actions):
        if other_act != act:
            bpy.data.actions.remove(other_act, do_unlink=True)

    bind_action_with_slot(arm, act)

    scene = bpy.context.scene
    scene.render.fps = 30
    frame_start = int(round(act.frame_range[0]))
    frame_end = max(frame_start + 1, int(round(act.frame_range[1])))
    scene.frame_start = frame_start
    scene.frame_end = frame_end

    max_delta = sample_bone_delta(scene, arm, frame_start, frame_end)
    if max_delta < 1e-4:
        raise RuntimeError(
            f"Action '{action_name}' appears static (max_delta={max_delta:.6f}) — refusing to export T-pose!"
        )

    bpy.ops.object.select_all(action="DESELECT")
    arm.select_set(True)
    bpy.context.view_layer.objects.active = arm

    scene.frame_set(frame_start)
    bpy.context.view_layer.update()

    bpy.ops.export_scene.fbx(
        filepath=out_fbx_path,
        use_selection=True,
        object_types={"ARMATURE"},
        apply_scale_options="FBX_SCALE_ALL",
        add_leaf_bones=False,
        bake_anim=True,
        bake_anim_use_all_bones=True,
        bake_anim_use_nla_strips=False,
        bake_anim_use_all_actions=False,
        bake_anim_force_startend_keying=True,
        bake_anim_step=1.0,
        bake_anim_simplify_factor=0.01,
    )

    size_bytes = os.path.getsize(out_fbx_path)
    print(
        f"EXPORTED {os.path.basename(out_fbx_path)} <- {action_name} "
        f"(frames={frame_start}..{frame_end}, maxBoneDelta={max_delta:.4f}, bytes={size_bytes})"
    )


def main() -> None:
    args = parse_args()
    os.makedirs(args.out_dir, exist_ok=True)

    for action_name, out_name in UAL1_CLIPS:
        export_clip_from_glb(args.ual1, action_name, os.path.join(args.out_dir, out_name))
    for action_name, out_name in UAL2_CLIPS:
        export_clip_from_glb(args.ual2, action_name, os.path.join(args.out_dir, out_name))

    print(f"All {len(UAL1_CLIPS) + len(UAL2_CLIPS)} daily animation clips exported cleanly.")


if __name__ == "__main__":
    main()
