#!/usr/bin/env python3
"""
Generate a seamless looping stereo high-altitude sky-island afternoon breeze ambience WAV.
Licensed under the MIT License (ContextIsles project-original procedural audio).

Usage:
    python3 tools/audio/generate_observatory_wind_ambience.py \
        --out unity/Assets/AssetsFree/Audio/Ambient/amb_observatory_breeze.wav
"""

import argparse
import math
import os
import random
import struct
import wave


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="Synthesize seamless sky-island breeze ambience WAV.")
    parser.add_argument(
        "--out",
        default="unity/Assets/AssetsFree/Audio/Ambient/amb_observatory_breeze.wav",
        help="Output WAV path (16-bit PCM stereo, 44.1 kHz).",
    )
    parser.add_argument("--duration", type=float, default=24.0, help="Loop duration in seconds.")
    parser.add_argument("--crossfade", type=float, default=3.0, help="Equal-power wrap crossfade seconds.")
    parser.add_argument("--sample-rate", type=int, default=44100, help="Sample rate in Hz.")
    parser.add_argument("--target-rms-db", type=float, default=-27.0, help="Target RMS level in dBFS.")
    parser.add_argument("--max-peak-db", type=float, default=-12.0, help="Maximum peak ceiling in dBFS.")
    parser.add_argument("--seed", type=int, default=20270101, help="Deterministic PRNG seed.")
    return parser.parse_args()


def biquad_lowpass_coeffs(cutoff_hz: float, sr: int, q: float = 0.7071):
    w0 = 2.0 * math.pi * cutoff_hz / sr
    cos_w0 = math.cos(w0)
    alpha = math.sin(w0) / (2.0 * q)
    b0 = (1.0 - cos_w0) * 0.5
    b1 = 1.0 - cos_w0
    b2 = b0
    a0 = 1.0 + alpha
    a1 = -2.0 * cos_w0
    a2 = 1.0 - alpha
    return (b0 / a0, b1 / a0, b2 / a0, a1 / a0, a2 / a0)


def biquad_highpass_coeffs(cutoff_hz: float, sr: int, q: float = 0.7071):
    w0 = 2.0 * math.pi * cutoff_hz / sr
    cos_w0 = math.cos(w0)
    alpha = math.sin(w0) / (2.0 * q)
    b0 = (1.0 + cos_w0) * 0.5
    b1 = -(1.0 + cos_w0)
    b2 = b0
    a0 = 1.0 + alpha
    a1 = -2.0 * cos_w0
    a2 = 1.0 - alpha
    return (b0 / a0, b1 / a0, b2 / a0, a1 / a0, a2 / a0)


def biquad_bandpass_coeffs(center_hz: float, sr: int, q: float = 1.4):
    w0 = 2.0 * math.pi * center_hz / sr
    cos_w0 = math.cos(w0)
    alpha = math.sin(w0) / (2.0 * q)
    b0 = alpha
    b1 = 0.0
    b2 = -alpha
    a0 = 1.0 + alpha
    a1 = -2.0 * cos_w0
    a2 = 1.0 - alpha
    return (b0 / a0, b1 / a0, b2 / a0, a1 / a0, a2 / a0)


def apply_biquad(samples, coeffs):
    b0, b1, b2, a1, a2 = coeffs
    x1 = x2 = y1 = y2 = 0.0
    out = [0.0] * len(samples)
    for i, x0 in enumerate(samples):
        y0 = b0 * x0 + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2
        x2 = x1
        x1 = x0
        y2 = y1
        y1 = y0
        out[i] = y0
    return out


def pink_noise(length: int, rng: random.Random):
    """Voss/Kellet-style pink noise filter for warm organic airflow."""
    b0 = b1 = b2 = b3 = b4 = b5 = b6 = 0.0
    out = [0.0] * length
    for i in range(length):
        white = rng.uniform(-1.0, 1.0)
        b0 = 0.99886 * b0 + white * 0.0555179
        b1 = 0.99332 * b1 + white * 0.0750759
        b2 = 0.96900 * b2 + white * 0.1538520
        b3 = 0.86650 * b3 + white * 0.3104856
        b4 = 0.55000 * b4 + white * 0.5329522
        b5 = -0.7616 * b5 - white * 0.0168980
        out[i] = (b0 + b1 + b2 + b3 + b4 + b5 + b6 + white * 0.5362) * 0.085
        b6 = white * 0.115926
    return out


def brown_noise(length: int, rng: random.Random):
    state = 0.0
    out = [0.0] * length
    for i in range(length):
        white = rng.uniform(-1.0, 1.0)
        state = (state + 0.024 * white) / 1.024
        out[i] = state * 2.8
    return out


def synthesize_channel(total_len: int, sr: int, duration: float, phase_offset: float, rng: random.Random):
    pink = pink_noise(total_len, rng)
    brown = brown_noise(total_len, rng)

    # Core warm body (cut rumble < 70 Hz, cut harsh hiss > 4.2 kHz)
    body = [0.62 * p + 0.38 * b for p, b in zip(pink, brown)]
    body = apply_biquad(body, biquad_highpass_coeffs(72.0, sr, q=0.707))
    body = apply_biquad(body, biquad_lowpass_coeffs(1350.0, sr, q=0.65))

    # Gentle high-altitude airy breeze shimmer (soft 1.2k-3.8k band)
    airy = apply_biquad(pink, biquad_bandpass_coeffs(1650.0, sr, q=0.95))
    airy = apply_biquad(airy, biquad_lowpass_coeffs(3900.0, sr, q=0.707))

    # Soft harmonic whistling edge evocative of limestone observatory arches (very subtle)
    arch = apply_biquad(pink, biquad_bandpass_coeffs(540.0, sr, q=2.6))

    # Slow organic gust LFOs whose cycles divide loop duration cleanly (periods: 24s, 12s, 8s, 6s)
    two_pi = 2.0 * math.pi
    out = [0.0] * total_len
    for i in range(total_len):
        t = i / float(sr)
        # Cycles over duration
        c1 = two_pi * (t / duration) + phase_offset
        c2 = two_pi * (2.0 * t / duration) + phase_offset * 1.37
        c3 = two_pi * (3.0 * t / duration) - phase_offset * 0.71
        c4 = two_pi * (4.0 * t / duration) + phase_offset * 0.43

        gust = 0.68 + 0.18 * math.sin(c1) + 0.10 * math.sin(c2) + 0.06 * math.sin(c3)
        gust = max(0.32, gust)

        airy_env = 0.16 + 0.11 * max(0.0, math.sin(c2 + 0.4)) + 0.07 * math.sin(c4)
        arch_env = 0.09 * (0.5 + 0.5 * math.sin(c1 + 1.1)) * (0.5 + 0.5 * math.sin(c3))

        out[i] = body[i] * gust + airy[i] * airy_env + arch[i] * arch_env
    return out


def wrap_equal_power(samples, xfade_len: int):
    loop_len = len(samples) - xfade_len
    out = samples[:loop_len]
    for i in range(xfade_len):
        u = i / float(xfade_len)
        fade_in = math.sin(u * math.pi * 0.5)
        fade_out = math.cos(u * math.pi * 0.5)
        out[i] = samples[i] * fade_in + samples[loop_len + i] * fade_out
    # Tiny 16-sample cosine tie across seam so sample-0 vs sample-last delta stays < 0.001.
    seam = min(16, loop_len // 16)
    target = 0.5 * (out[0] + out[-1])
    for i in range(seam):
        w = 0.5 * (1.0 - math.cos(math.pi * (i / float(seam))))
        out[i] = target + (out[i] - target) * w
        out[-1 - i] = target + (out[-1 - i] - target) * w
    return out


def main() -> None:
    args = parse_args()
    sr = args.sample_rate
    loop_len = int(round(args.duration * sr))
    xfade_len = int(round(args.crossfade * sr))
    # Warm-up tail folded back cleanly for filter settling and equal-power loop wrap
    warmup = sr * 1
    total_len = loop_len + xfade_len + warmup

    rng_l = random.Random(args.seed)
    rng_r = random.Random(args.seed + 7919)

    left_raw = synthesize_channel(total_len, sr, args.duration, phase_offset=0.0, rng=rng_l)[warmup:]
    right_raw = synthesize_channel(total_len, sr, args.duration, phase_offset=1.15, rng=rng_r)[warmup:]

    # Light decorrelated mid-side blend so stereo image feels spacious yet anchored
    left = wrap_equal_power(left_raw, xfade_len)
    right = wrap_equal_power(right_raw, xfade_len)

    # Remove tiny DC offset per channel
    mean_l = sum(left) / len(left)
    mean_r = sum(right) / len(right)
    left = [x - mean_l for x in left]
    right = [x - mean_r for x in right]

    # Gentle normalization to target RMS with peak ceiling
    sum_sq = sum(x * x for x in left) + sum(x * x for x in right)
    rms = math.sqrt(sum_sq / (2.0 * len(left)))
    peak = max(max(abs(x) for x in left), max(abs(x) for x in right))
    target_rms = 10.0 ** (args.target_rms_db / 20.0)
    max_peak = 10.0 ** (args.max_peak_db / 20.0)

    gain = target_rms / max(rms, 1e-12)
    if peak * gain > max_peak:
        gain = max_peak / max(peak, 1e-12)

    left = [max(-1.0, min(1.0, x * gain)) for x in left]
    right = [max(-1.0, min(1.0, x * gain)) for x in right]

    # Compute final metrics
    final_rms = math.sqrt((sum(x * x for x in left) + sum(x * x for x in right)) / (2.0 * len(left)))
    final_peak = max(max(abs(x) for x in left), max(abs(x) for x in right))
    boundary_delta = max(abs(left[0] - left[-1]), abs(right[0] - right[-1]))

    os.makedirs(os.path.dirname(os.path.abspath(args.out)), exist_ok=True)
    with wave.open(args.out, "wb") as wf:
        wf.setnchannels(2)
        wf.setsampwidth(2)
        wf.setframerate(sr)
        frames = bytearray()
        for l_val, r_val in zip(left, right):
            frames += struct.pack("<hh", int(round(l_val * 32767.0)), int(round(r_val * 32767.0)))
        wf.writeframes(bytes(frames))

    print(
        f"Generated {args.out}: duration={len(left) / sr:.2f}s, ch=2, sr={sr}Hz, "
        f"RMS={20.0 * math.log10(max(final_rms, 1e-12)):.2f} dBFS, "
        f"peak={20.0 * math.log10(max(final_peak, 1e-12)):.2f} dBFS, "
        f"boundaryDelta={boundary_delta:.5f}"
    )


if __name__ == "__main__":
    main()
