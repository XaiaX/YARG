"""Add audited folder fingerprints to an Elite Upgrades package without changing its MIDI or DTA."""
import argparse
import csv
import json
from pathlib import Path
import re
import shutil
from zipfile import ZipFile

DEFAULT_INDEX = Path(__file__).resolve().parent / 'data' / 'elite_drum_fingerprints_v1.tsv'


def read_fingerprints(path):
    groups = {}
    with path.open(encoding='utf-8', newline='') as source:
        for row in csv.DictReader(source, delimiter='\t'):
            node = row['node']
            timing = row['timing_sha256']
            drums = [row['drums_sha256']]
            variant = row['updated_drums_sha256_if_changed']
            if variant and variant != drums[0]:
                drums.append(variant)
            if not node or not all(re.fullmatch('[0-9a-f]{64}', h) for h in [timing, *drums]):
                raise ValueError(f'Invalid drum reference for {node!r}')
            signatures = groups.setdefault(node, {}).setdefault(timing, [])
            if any(digest in signatures for digest in drums):
                raise ValueError(f'Duplicate drum and timing reference for {node!r}')
            signatures.extend(drums)
    if not groups:
        raise ValueError('No eligible drum references')
    records = {}
    for node, by_timing in groups.items():
        first, *others = [{'Timing': timing, 'Drums': drums} for timing, drums in by_timing.items()]
        if others:
            first['Alternates'] = others
        records[node] = first
    return records


def index_upgrades(source, target, table=DEFAULT_INDEX):
    records = read_fingerprints(table)
    count = 0
    with ZipFile(source) as original:
        manifest = json.loads(original.read('manifest.json'))
        if manifest['Kind'] != 'upgrades':
            raise ValueError('Expected an Upgrades package')
        for asset in manifest['Assets']:
            asset.pop('EliteDrumMatchV1', None)
            path = asset['Path']
            if path.endswith('_plus.mid') and (record := records.get(path[:-len('_plus.mid')])):
                asset['EliteDrumMatchV1'] = record
                count += 1
        with target.open('xb') as output:
            try:
                with ZipFile(output, 'w') as indexed:
                    for entry in original.infolist():
                        if entry.filename == 'manifest.json':
                            indexed.writestr(entry, json.dumps(manifest, separators=(',', ':')).encode())
                        else:
                            with original.open(entry) as src, indexed.open(entry, 'w') as dst:
                                shutil.copyfileobj(src, dst)
            except BaseException:
                output.close()
                target.unlink(missing_ok=True)
                raise
    return count


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('source', type=Path)
    parser.add_argument('output', type=Path)
    parser.add_argument('--fingerprints', type=Path, default=DEFAULT_INDEX)
    args = parser.parse_args()
    count = index_upgrades(args.source, args.output, args.fingerprints)
    print(f'Indexed {count} Elite upgrades in {args.output}')
