"""Sample CPU and working set on a Linux cgroup v2 Docker host once per second."""
import json
import os
from pathlib import Path
import subprocess
import time

def containers():
    lines = subprocess.check_output(
        ['docker', 'ps', '--no-trunc', '--format', '{{.Names}} {{.ID}}'], text=True
    ).splitlines()
    for line in lines:
        name, ident = line.split()
        if name.startswith('tyma-lab-'):
            yield name.removeprefix('tyma-lab-').removesuffix('-1'), Path(
                '/sys/fs/cgroup/system.slice', f'docker-{ident}.scope')

def fields(path):
    return {name: int(value) for name, value in (s.split() for s in path.read_text().splitlines())}

cores = os.cpu_count()
total = int(Path("/proc/meminfo").read_text().split("MemTotal:")[1].split()[0]) // 1024
previous = {}
while True:
    now = time.monotonic()
    sample = {}
    for service, path in containers():
        try:
            usage = fields(path / 'cpu.stat')['usage_usec']
            rss = int((path / 'memory.current').read_text()) - fields(path / 'memory.stat')['inactive_file']
        except FileNotFoundError:
            continue
        then, before = previous.get(path, (now - 1, usage))
        previous[path] = now, usage
        sample[service] = [round((usage - before) / (now - then) / 10000, 1), round(rss / 1048576, 1)]
    available = int(Path('/proc/meminfo').read_text().split('MemAvailable:')[1].split()[0])
    cpu = list(map(int, Path('/proc/stat').read_text().splitlines()[0].split()[1:9]))
    print(json.dumps(dict(ms=int(time.time()*1000), cores=cores, totalMiB=total, availableMiB=available//1024, cpu=cpu,
                          services=sample), separators=(',', ':')), flush=True)
    time.sleep(max(.1, 1 - (time.monotonic() - now)))
