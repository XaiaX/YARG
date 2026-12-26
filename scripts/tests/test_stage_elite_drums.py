# pattern: Imperative Shell
from pathlib import Path
import sys
import json
from zipfile import ZipFile
import tempfile
import unittest
from types import SimpleNamespace
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import elite_release
import stage_elite_drums


class EliteReleaseTests(unittest.TestCase):
    def test_index_keeps_original_timing_and_only_verified_drum_aliases(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            source = root / 'input.yargup'
            target = root / 'output.yargup'
            table = root / 'data.tsv'
            timing, base, variant = ('a' * 64, 'b' * 64, 'c' * 64)
            table.write_text('node\ttiming_sha256\tdrums_sha256\tupdated_drums_sha256_if_changed\n'
                             f'first\t{timing}\t{base}\t{variant}\n'
                             f'first\t{variant}\t{timing}\t\n'
                             f'first\t{timing}\t{timing}\t\n')
            manifest = {'Kind': 'upgrades', 'Assets': [{'Path': 'first_plus.mid'}, {'Path': 'other_plus.mid'}]}
            with ZipFile(source, 'w') as archive:
                archive.writestr('manifest.json', json.dumps(manifest))
                archive.writestr('blobs/test', b'unchanged')
            stage_elite_drums.index_upgrades(source, target, table)
            with ZipFile(target) as archive:
                first, other = json.loads(archive.read('manifest.json'))['Assets']
                self.assertEqual(first['EliteDrumMatchV1'], {
                    'Timing': timing, 'Drums': [base, variant, timing],
                    'Alternates': [{'Timing': variant, 'Drums': [timing]}],
                })
                self.assertNotIn('EliteDrumMatchV1', other)
                self.assertEqual(archive.read('blobs/test'), b'unchanged')
            with self.assertRaises(FileExistsError):
                stage_elite_drums.index_upgrades(source, target, table)
            with table.open('a') as output:
                output.write(f'first\t{timing}\t{variant}\t\n')
            with self.assertRaisesRegex(ValueError, 'Duplicate drum'):
                stage_elite_drums.index_upgrades(source, root / 'duplicate.yargup', table)

    def test_generation_uses_the_single_resolved_drum_reference(self):
        sources = Path('/sources')
        self.assertEqual(stage_elite_drums.generation_reference(sources), sources / 'reference_drum_parts.yargup')

    def test_generator_invocation_passes_only_the_resolved_reference(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            reference = root / 'reference_drum_parts'
            with patch.object(stage_elite_drums.subprocess, 'run', return_value=SimpleNamespace(returncode=0)) as run:
                stage_elite_drums.generate(['yacht'], root / 'generator.py', reference, None, root / 'generated')
            arguments = run.call_args.args[0]
            self.assertEqual(arguments[arguments.index('--sources') + 1], reference)
            self.assertNotIn('--updates', arguments)

    def test_authored_replaces_entire_entry_and_adds_authored_only_songs(self):
        generated = [('foo', '(foo (elite_drums_author "Generated"))'), ('base', '(base (rank (elite_drums 42)))')]
        authored = [('Foo', '(Foo (drums_panning audience))'), ('extra', '(extra (drums_panning drummer))')]
        combined = elite_release.overlay(generated, authored)
        self.assertEqual(combined, [
            ('base', generated[1][1], False),
            ('extra', authored[1][1], True),
            ('Foo', authored[0][1], True),
        ])

    def test_dragonforce_combined_release_shares_the_double_kick_chart(self):
        with tempfile.TemporaryDirectory() as temp:
            combined = Path(temp)
            source = combined / 'throughthefireandflames_plus.mid'
            rb4 = combined / 'throughthefireandflamesrb4_plus.mid'
            source.write_bytes(b'double kick')
            rb4.write_bytes(b'single kick')
            with patch.object(stage_elite_drums, 'cli_json', return_value={'hits': [{'isDoubleKick': True}]}) as inspect:
                stage_elite_drums.share_dragonforce_chart(combined, ['yacht'])
                inspect.assert_called_once_with(['yacht'], 'elite-drums', 'inspect', source, '--json')
            self.assertEqual(rb4.read_bytes(), b'double kick')
            self.assertEqual(source.read_bytes(), b'double kick')

    def test_dragonforce_missing_double_kicks_stops_staging(self):
        with tempfile.TemporaryDirectory() as temp:
            combined = Path(temp)
            (combined / 'throughthefireandflames_plus.mid').write_bytes(b'no kicks')
            rb4 = combined / 'throughthefireandflamesrb4_plus.mid'
            rb4.write_bytes(b'original')
            with patch.object(stage_elite_drums, 'cli_json', return_value={'hits': [{'isDoubleKick': False}]}):
                with self.assertRaisesRegex(ValueError, 'double kicks'):
                    stage_elite_drums.share_dragonforce_chart(combined, ['yacht'])
            self.assertEqual(rb4.read_bytes(), b'original')

    def test_playlist_recomputes_marker_and_deduplicates_title_aliases(self):
        self.assertEqual(elite_release.format_playlist([
            ('Toto - Rosanna', False, False),
            ('Metallica - Fuel (+)', False, True),
            ('Metallica - Fuel', True, False),
            ('A Band - Song (+)', False, False),
        ]), 'A Band - Song\nMetallica - Fuel (+) — Only the 2x kicks have been checked. Other Elite Drums features are unverified.\nToto - Rosanna\n')
        self.assertEqual(elite_release.song_label({'songId': 'rosanna'}, {},
            '(rosanna\n\n   ; Toto - Rosanna (+)\n   (rank (elite_drums 353))\n)'), 'Toto - Rosanna (+)')

    def test_known_omissions_do_not_mask_a_shared_input_failure(self):
        report = {'status': 'failed', 'errors': ['bad chart'],
                  'songs': [{'id': 'Broken', 'outcome': 'failed', 'error': 'bad chart'}]}
        self.assertEqual(elite_release.checked_omissions(report, {'broken'}), ['Broken'])
        with self.assertRaises(ValueError):
            elite_release.checked_omissions(dict(report, errors=['bad chart', 'cannot read Updates']), {'broken'})
        with self.assertRaises(ValueError):
            elite_release.checked_omissions(report, set())

    def test_staging_keeps_stable_paths_and_archives_replaced_files(self):
        with tempfile.TemporaryDirectory() as root:
            root = Path(root)
            stage = root / 'release-staging'
            stage.mkdir()
            source = root / 'prepared'
            source.mkdir()
            for name in stage_elite_drums.RELEASE_FILES[:-1]:
                (source / name).write_text(name)
            with self.assertRaises(OSError):
                stage_elite_drums.stage_release(source, stage)
            self.assertEqual(list(stage.iterdir()), [])
            (source / stage_elite_drums.RELEASE_FILES[-1]).write_text('Artist - Title\n')
            build = stage / 'linux-nightly.tar.gz'
            build.write_bytes(b'keep this build')
            result = stage_elite_drums.stage_release(source, stage)
            self.assertEqual(result, stage)
            current_files = {'elite_updates_hand_edited.yargup', 'elite_updates_combined.yargup',
                             'hand_edited_songs.txt', build.name}
            self.assertEqual({path.name for path in stage.iterdir()}, current_files)
            name = stage_elite_drums.RELEASE_FILES[0]
            (source / name).write_text('newest')
            stage_elite_drums.stage_release(source, stage)
            self.assertEqual({path.name for path in stage.iterdir()}, current_files)
            self.assertEqual((stage / name).read_text(), 'newest')
            old, = (root / 'release-staging-archive').glob(f'elite-drums-*/{name}')
            self.assertEqual(old.read_text(), name)
            self.assertEqual(build.read_bytes(), b'keep this build')
