"""Python 3.11+. Summarize local play.log and optional PresentMon frames.csv.
Usage: python summarize.py SESSION_FOLDER [SESSION_FOLDER ...]
Only prints timing aggregates and ordinal run numbers, never file contents or paths.
"""
import csv
import json
import math
import re
import sys
from datetime import datetime, timedelta
from pathlib import Path

def timepoint(text):
    return datetime.fromisoformat(text[:26]).replace(tzinfo=None)

def distribution(samples):
    ordered = sorted(samples)
    if not ordered:
        return None
    q = lambda fraction: round(ordered[math.ceil(len(ordered) * fraction) - 1], 2)
    return dict(count=len(ordered), p50_ms=q(.5), p95_ms=q(.95), p99_ms=q(.99),
                peak_ms=q(1), ge100_ms=sum(x >= 100 for x in ordered))

def renderer(folder):
    # Start at the first reporting boundary after DLSS initialization.
    # Drop its own timing window since it can include pre-DLSS loading.
    times = []
    draws = {}
    armed = False
    with (folder / 'play.log').open(encoding='utf-8-sig', errors='replace') as src:
        for line in src:
            line = re.sub(r'\x1b\[[\d;]*m', '', line)
            if 'DLSS: feature made render=' in line:
                armed = True
            if times and 'draws/frame' in line:
                draw = re.search(r'(\d+) draws/frame', line)
                if draw and abs((timepoint(line) - times[-1][0]).total_seconds()) < 1:
                    draws[times[-1][0]] = int(draw[1])
            if not armed or 'times between presents over ' not in line:
                continue
            n = re.search(r'times between presents over (\d+) frames', line)
            peak = re.search(r'longest ([\d.]+)', line)
            if not n or not peak:
                raise ValueError('missing timing fields')
            times.append((timepoint(line), int(n[1]), float(peak[1])))
    result = {}
    if len(times) < 2:
        return result, None, None
    start, stop = times[0][0], times[-1][0]
    intervals = [(b[0] - a[0]).total_seconds() for a,b in zip(times,times[1:])]
    if min(intervals) <= 0 or max(intervals) > 10:
        raise ValueError('discontinuous renderer reports')
    sec = (stop-start).total_seconds()
    count = sum(row[1] for row in times[1:])
    result.update(seconds=round(sec,3), renderer_frames=count, renderer_fps=round(count/sec,2),
                  mean_render_interval_ms=round(1000*sec/count,2),
                  windows=len(intervals), windows_with_ge100_ms=sum(row[2]>=100 for row in times[1:]),
                  worst_render_interval_ms=max(row[2] for row in times[1:]))
    # Optional workload sensitivity check. This filter cannot identify gameplay.
    if all(end in draws for end, _, _ in times[1:]):
        heavy = [(n, dt) for (end, n, _), dt in zip(times[1:], intervals) if draws[end] >= 5000]
        if heavy:
            frames = sum(n for n, _ in heavy)
            duration = sum(dt for _, dt in heavy)
            result['windows_ge5000_draws_per_frame'] = dict(
                windows=len(heavy), frames=frames, seconds=round(duration,3),
                renderer_fps=round(frames/duration,2))
    return result, start, stop

def presentmon(path, start, stop):
    # CPUStartDateTime in these recordings has a whole-hour timezone offset.
    # Estimate from the end of the capture and reject a residual above 10 s.
    durations, latency, present, full = [], [], [], []
    stream = None
    first = last = None
    with path.open(encoding='utf-8-sig', newline='') as src:
        for r in csv.DictReader(src):
            identity = r['ProcessID'], r['SwapChainAddress']
            if stream is None:
                stream = identity
                first = timepoint(r['CPUStartDateTime'])
            if stream != identity:
                raise ValueError('multiple present streams require separate analysis')
            last = timepoint(r['CPUStartDateTime'])
            interval = float(r['FrameTime'])
            full.append(interval)
    if not full:
        raise ValueError('no frames')
    offset = round((stop-last).total_seconds()/3600)
    adjusted = timedelta(hours=offset)
    if abs((stop-(last+adjusted)).total_seconds()) > 10 or first+adjusted > start:
        raise ValueError('cannot align clocks')
    with path.open(encoding='utf-8-sig', newline='') as src:
        for r in csv.DictReader(src):
            stamp = timepoint(r['CPUStartDateTime']) + adjusted
            if not start <= stamp < stop:
                continue
            present.append(float(r['FrameTime']))
            if r['DisplayedTime'] not in ('NA', '') and float(r['DisplayedTime'])>0:
                durations.append(float(r['DisplayedTime']))
                if r['DisplayLatency'] not in ('NA',''):
                    latency.append(float(r['DisplayLatency']))
    if not durations:
        return dict(full_capture_FrameTime=distribution(full))
    return dict(display_fps=round(1000*len(durations)/sum(durations),2),
                display_seconds=round(sum(durations)/1000,3), DisplayedTime=distribution(durations),
                DisplayLatency=distribution(latency), FrameTime=distribution(present),
                full_capture_FrameTime=distribution(full))

if __name__=='__main__':
    for run, path in enumerate(sys.argv[1:],1):
        folder = Path(path)
        try:
            summary, a, b = renderer(folder)
            frames = folder / 'frames.csv'
            if a and frames.is_file():
                summary.update(presentmon(frames, a, b))
            print(json.dumps(dict(run=run, **summary)))
        except (OSError, ValueError, KeyError, IndexError, csv.Error):
            print(json.dumps(dict(run=run, error='Check session files, schema, timestamps and stream count.')))
