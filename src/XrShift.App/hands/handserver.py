"""XrShift hand tracking helper.

Reads the glasses' own camera stream (TCP 169.254.2.1:52997; the glasses send it by themselves while they are in
Anchor mode), finds hands with Google's MediaPipe hand landmarker, and sends what it finds to XrShift as small
JSON messages over UDP on this PC only (127.0.0.1). It never sends anything to the glasses: starting the camera
from the PC gets it stuck, and stopping it hangs the glasses' control channel.

usage: python handserver.py --model hand_landmarker.task [--port 52411] [--host 169.254.2.1]
       python handserver.py --model ... --replay recording.bin     (frames saved as raw camera messages)
Messages, one per camera frame, or one a second with no camera:
  {"t": seconds, "camera": true, "w": 504, "h": 378, "lum": 0..255, "sd": contrast,
   "hands": [{"score": 0.97, "side": "Left", "points": [[x, y, z], x21]}]}
And four times a second a small picture of what the camera sees, with the hand drawn on it, for the settings
window: b"XRPV" followed by a JPEG. It goes to XrShift on this PC only and is never written to disk.
  {"t": seconds, "camera": false}
x and y are 0..1 across the camera picture (x to the right, y down), z is MediaPipe's relative depth.
"""
import argparse
import json
import os
import socket
import struct
import sys
import time

import numpy as np
import cv2
import mediapipe as mp
from mediapipe.tasks.python import BaseOptions, vision

FRAME_ID = 10056
HEADER = 320                 # bytes of frame header after the 6-byte message framing
STRIDE, ROWS = 512, 378      # bytes per picture row, rows


def parse_args():
    p = argparse.ArgumentParser()
    p.add_argument("--model", required=True)
    p.add_argument("--host", default="169.254.2.1")
    p.add_argument("--camera-port", type=int, default=52997)
    p.add_argument("--port", type=int, default=52411, help="UDP port on 127.0.0.1 that XrShift listens on")
    p.add_argument("--replay", help="read camera messages from a file instead of the glasses")
    p.add_argument("--hands", type=int, default=2)
    p.add_argument("--light", type=int, default=1, help="help for the dark camera picture: 0 off, 1 auto, 2 strong")
    return p.parse_args()


def read_exact(sock, n):
    buf = bytearray()
    while len(buf) < n:
        chunk = sock.recv(min(1 << 16, n - len(buf)))
        if not chunk:
            raise ConnectionError("camera connection closed")
        buf += chunk
    return bytes(buf)


def frames_from_socket(host, port, on_idle):
    """Yields (picture, width) for every camera frame, reconnecting for as long as it takes."""
    while True:
        try:
            sock = socket.create_connection((host, port), timeout=3)
            sock.settimeout(1.0)
        except OSError:
            on_idle()
            time.sleep(1.0)
            continue
        try:
            while True:
                try:
                    head = read_exact(sock, 6)
                except socket.timeout:
                    on_idle()  # connected, but the glasses are not streaming (Follow mode)
                    continue
                ident, length = struct.unpack(">HI", head)
                sock.settimeout(3.0)
                body = read_exact(sock, length)
                sock.settimeout(1.0)
                if ident != FRAME_ID or length < HEADER - 6 + STRIDE * ROWS:
                    continue
                yield picture_of(head + body) + (head + body,)
        except (OSError, ConnectionError):
            on_idle()
            time.sleep(0.5)
        finally:
            try:
                sock.close()
            except OSError:
                pass


def frames_from_file(path):
    with open(path, "rb") as f:
        data = f.read()
    at = 0
    while at + 6 <= len(data):
        ident, length = struct.unpack_from(">HI", data, at)
        packet = data[at:at + 6 + length]
        at += 6 + length
        if ident == FRAME_ID and len(packet) >= 6 + length:
            yield picture_of(packet) + (packet,)
            time.sleep(1 / 15)


def picture_of(packet):
    width = struct.unpack_from("<I", packet, 11)[0] or 504
    width = min(width, STRIDE)
    pixels = np.frombuffer(packet, dtype=np.uint8, count=STRIDE * ROWS, offset=len(packet) - STRIDE * ROWS)
    return pixels.reshape(ROWS, STRIDE)[:, :width], width


BONES = [(0, 1), (1, 2), (2, 3), (3, 4), (0, 5), (5, 6), (6, 7), (7, 8), (5, 9), (9, 10), (10, 11), (11, 12),
         (9, 13), (13, 14), (14, 15), (15, 16), (13, 17), (0, 17), (17, 18), (18, 19), (19, 20)]


def preview_of(grey, hands):
    """A half-size picture with the hands drawn on it, as JPEG bytes."""
    h, w = grey.shape
    small = cv2.cvtColor(cv2.resize(grey, (w // 2, h // 2), interpolation=cv2.INTER_AREA), cv2.COLOR_GRAY2BGR)
    for hand in hands:
        pts = [(int(p[0] * (w // 2)), int(p[1] * (h // 2))) for p in hand["points"]]
        for a, b in BONES:
            cv2.line(small, pts[a], pts[b], (255, 214, 94), 2, cv2.LINE_AA)
        for p in pts:
            cv2.circle(small, p, 3, (255, 255, 255), -1, cv2.LINE_AA)
    ok, jpeg = cv2.imencode(".jpg", small, [cv2.IMWRITE_JPEG_QUALITY, 70])
    return jpeg.tobytes() if ok else None


def main():
    args = parse_args()
    out = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    target = ("127.0.0.1", args.port)
    started = time.monotonic()
    last_idle = [0.0]

    def send(message):
        try:
            out.sendto(json.dumps(message, separators=(",", ":")).encode(), target)
        except OSError:
            pass

    def idle():
        now = time.monotonic()
        if now - last_idle[0] >= 1.0:
            last_idle[0] = now
            send({"t": round(now - started, 3), "camera": False})

    options = vision.HandLandmarkerOptions(
        base_options=BaseOptions(model_asset_path=args.model),
        running_mode=vision.RunningMode.VIDEO,
        num_hands=args.hands,
        min_hand_detection_confidence=0.35,
        min_hand_presence_confidence=0.4,
        min_tracking_confidence=0.4,
    )
    # A second look, at the middle of the picture enlarged, when the whole picture shows no hand: a hand held
    # further away is small in this low-resolution camera, and the detector misses small hands.
    zoom_options = vision.HandLandmarkerOptions(
        base_options=BaseOptions(model_asset_path=args.model),
        running_mode=vision.RunningMode.IMAGE,
        num_hands=args.hands,
        min_hand_detection_confidence=0.35,
        min_hand_presence_confidence=0.4,
    )
    # The glasses' camera is set up for their own tracking: its picture is dark even in a lit room (about 30 of 255
    # measured on 2026-11-30). Auto: stretch each picture so its darkest and brightest few percent span the whole
    # range (eased over frames, so it does not pump), then a curve that brings the middle tones to mid-grey, then
    # a light local evening-out. Strong: the same, smoothed against the noise that brightening brings out.
    clahe = cv2.createCLAHE(clipLimit=3.0 if args.light >= 2 else 2.0, tileGridSize=(8, 8))
    level = [None, None]
    curve = [None, 0.0]

    def expose(raw, sample):
        lo, hi = (float(v) for v in np.percentile(sample, (2, 99.5)))
        if level[0] is None:
            level[0], level[1] = lo, hi
        else:
            level[0] += (lo - level[0]) * 0.2
            level[1] += (hi - level[1]) * 0.2
        span = max(level[1] - level[0], 16.0)
        stretched = cv2.convertScaleAbs(raw, alpha=255.0 / span, beta=-level[0] * 255.0 / span)
        mid = max(float(stretched[::4, ::4].mean()) / 255.0, 0.02)
        gamma = min(1.0, max(0.35, np.log(0.45) / np.log(mid)))
        if curve[0] is None or abs(gamma - curve[1]) > 0.02:
            curve[0] = np.array([min(255, int(255 * (i / 255) ** gamma)) for i in range(256)], dtype=np.uint8)
            curve[1] = gamma
        return cv2.LUT(stretched, curve[0])
    last_preview = [0.0]
    source = frames_from_file(args.replay) if args.replay else frames_from_socket(args.host, args.camera_port, idle)
    last_ms = -1
    # Recording for tuning: when XrShift leaves a file named record-request next to this script's model, the next
    # 10 seconds of camera messages are saved as recording.bin (the --replay format) in the same folder. Only on
    # request, only on this PC.
    folder = os.path.dirname(os.path.abspath(args.model))
    request, recording = os.path.join(folder, "record-request"), os.path.join(folder, "recording.bin")
    record = [None, 0, 0.0]  # file, frames left, when last checked
    with vision.HandLandmarker.create_from_options(options) as landmarker, \
            vision.HandLandmarker.create_from_options(zoom_options) as zoomer:
        for picture, width, packet in source:
            now = time.monotonic()
            if record[0] is None and now - record[2] >= 1.0:
                record[2] = now
                if os.path.exists(request):
                    try:
                        os.remove(request)
                        record[0], record[1] = open(recording, "wb"), 150
                        send({"t": round(now - started, 3), "camera": True, "recording": "started"})
                    except OSError:
                        record[0] = None
            if record[0] is not None:
                record[0].write(packet)
                record[1] -= 1
                if record[1] <= 0:
                    record[0].close()
                    record[0] = None
                    send({"t": round(now - started, 3), "camera": True, "recording": "saved"})
            ms = int((now - started) * 1000)
            if ms <= last_ms:
                ms = last_ms + 1
            last_ms = ms
            raw = np.ascontiguousarray(picture)
            sample = raw[::4, ::4]
            lum, sd = float(sample.mean()), float(sample.std())
            if args.light >= 2:
                grey = clahe.apply(cv2.GaussianBlur(expose(raw, sample), (3, 3), 0))
            elif args.light == 1:
                grey = clahe.apply(expose(raw, sample))
            else:
                grey = clahe.apply(raw)
            rgb = cv2.cvtColor(grey, cv2.COLOR_GRAY2RGB)
            result = landmarker.detect_for_video(mp.Image(image_format=mp.ImageFormat.SRGB, data=rgb), ms)

            def found(res, x0=0.0, y0=0.0, fx=1.0, fy=1.0):
                out = []
                for i, points in enumerate(res.hand_landmarks or []):
                    side = res.handedness[i][0] if res.handedness and i < len(res.handedness) and res.handedness[i] else None
                    out.append({
                        "score": round(side.score, 3) if side else 0.0,
                        "side": side.category_name if side else "",
                        "points": [[round(x0 + p.x * fx, 4), round(y0 + p.y * fy, 4), round(p.z * fx, 4)] for p in points],
                    })
                return out

            hands = found(result)
            if not hands:
                # The middle 60% of the picture, a little low (where a raised hand usually is), enlarged.
                h, w = rgb.shape[:2]
                cw, ch = int(w * 0.6), int(h * 0.6)
                x0, y0 = (w - cw) // 2, min(h - ch, int(h * 0.3))
                crop = cv2.resize(np.ascontiguousarray(rgb[y0:y0 + ch, x0:x0 + cw]), (w, h), interpolation=cv2.INTER_LINEAR)
                zoomed = zoomer.detect(mp.Image(image_format=mp.ImageFormat.SRGB, data=crop))
                hands = found(zoomed, x0 / w, y0 / h, cw / w, ch / h)
            send({"t": round(now - started, 3), "camera": True, "w": int(width), "h": int(picture.shape[0]),
                  "lum": round(lum), "sd": round(sd), "hands": hands})
            if now - last_preview[0] >= 0.25:
                last_preview[0] = now
                jpeg = preview_of(grey, hands)
                if jpeg and len(jpeg) < 60000:
                    try:
                        out.sendto(b"XRPV" + jpeg, target)
                    except OSError:
                        pass


if __name__ == "__main__":
    try:
        main()
    except KeyboardInterrupt:
        sys.exit(0)
