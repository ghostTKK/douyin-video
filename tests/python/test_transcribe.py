"""All fixtures are synthetic. No model, internet connection or user files required."""

import hashlib
import io
import json
import os
import shutil
import subprocess
import sys
import tempfile
import unittest
from contextlib import redirect_stderr, redirect_stdout
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import Mock, patch

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "tools" / "transcribe"))
import transcribe


class FakeModel:
    def __init__(self):
        self.calls = []

    def transcribe(self, stream, **options):
        data = stream.read()
        self.calls.append((data, options))
        info = SimpleNamespace(duration=65.5, duration_after_vad=1.2, language="zh")

        def segments():
            if data == b"corrupt":
                raise ValueError("bad audio\nmore details")
            if data == b"silence":
                return
            yield SimpleNamespace(start=0, end=0, text="  ")
            yield SimpleNamespace(start=59.9996, end=61.012, text=" 你好\n世界 ")
            yield SimpleNamespace(start=62, end=62, text="测试", avg_logprob=-1.0, no_speech_prob=0.02)

        return segments(), info


class TranscribeTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.base = Path(temp.name)
        self.source = self.base / "示例 视频.mp4"
        self.source.write_bytes(b"fixture")
        self.output = self.base / "结果"
        self.library = self.output / "本地导入"
        self.manifest = self.base / "清单.json"
        self.model = FakeModel()

    def execute(self, *args):
        stdout, stderr = io.StringIO(), io.StringIO()
        with patch.object(transcribe, "load_model", return_value=(self.model, "test")) as loader:
            with redirect_stdout(stdout), redirect_stderr(stderr):
                code = transcribe.run(["--output", str(self.output), *map(str, args)])
        self.loader = loader
        return code, stdout.getvalue(), stderr.getvalue()

    def test_manifest_with_bom_relative_paths_utf8_srt_and_metadata(self):
        self.manifest.write_text(json.dumps([self.source.name], ensure_ascii=False), encoding="utf-8-sig")
        code, stdout, stderr = self.execute("--manifest", self.manifest, "--model", "tiny", "--prompt", "词汇")
        self.assertEqual((code, stderr), (0, ""))
        self.assertIn("[1/1] 完成", stdout)
        self.loader.assert_called_once_with("tiny", False)
        self.assertEqual(self.model.calls, [(b"fixture", {"initial_prompt": "词汇", "vad_filter": True})])
        [result] = self.library.iterdir()
        self.assertTrue(result.name.startswith(self.source.stem + "_"))
        self.assertEqual((result / "video.transcript.txt").read_text(encoding="utf-8"), "你好 世界\n测试\n")
        self.assertEqual((result / "video.srt").read_text(encoding="utf-8"),
                         "1\n00:01:00,000 --> 00:01:01,012\n你好 世界\n\n"
                         "2\n00:01:02,000 --> 00:01:02,001\n测试\n\n")
        transcript = json.loads((result / "video.transcript.json").read_text(encoding="utf-8"))
        self.assertEqual(transcript["language"], "zh")
        self.assertEqual(transcript["segments"][1]["no_speech_prob"], 0.02)
        metadata = json.loads((result / "studio.metadata.json").read_text(encoding="utf-8"))
        self.assertEqual(metadata["source_path"], str(self.source.resolve()))
        self.assertEqual(metadata["sha256"], hashlib.sha256(b"fixture").hexdigest())

    def test_rerun_preserves_user_edits_and_source(self):
        self.assertEqual(self.execute(self.source)[0], 0)
        [folder] = self.library.iterdir()
        edited = folder / "video.transcript.txt"
        edited.write_text("人工校对", encoding="utf-8")
        self.assertEqual(self.execute(self.source)[0], 0)
        self.assertEqual(len(list(self.library.iterdir())), 2)
        self.assertEqual(edited.read_text(encoding="utf-8"), "人工校对")
        self.assertEqual(self.source.read_bytes(), b"fixture")

    @unittest.skipUnless(shutil.which("node"), "Node.js is needed for the order tool")
    def test_order_tool_can_match_and_export_generated_records(self):
        self.manifest.write_text(json.dumps([self.source.name]), encoding="utf-8")
        self.assertEqual(self.execute("--manifest", self.manifest)[0], 0)
        order = ROOT / "tools" / "transcript-order" / "order.cjs"
        dest = self.base / "编号文案"
        result = subprocess.run(["node", str(order), "export", str(self.manifest),
                                 "--library", str(self.library), "--output", str(dest)],
                                encoding="utf-8", capture_output=True, timeout=10)
        self.assertEqual(result.returncode, 0, result.stderr)
        [text] = dest.rglob("0001_*.txt")
        self.assertEqual(text.read_text(encoding="utf-8-sig"), "你好 世界\n测试")

    def test_missing_or_failed_input_does_not_block_subsequent_items(self):
        broken = self.base / "损坏.mp4"
        broken.write_bytes(b"corrupt")
        code, stdout, stderr = self.execute(self.base / "不存在.mp4", broken, self.source)
        self.assertEqual(code, 1)
        self.assertIn("已完成 1/3 条", stdout)
        self.assertEqual(len(stderr.splitlines()), 2)
        self.assertIn("文件不存在", stderr)
        self.assertEqual(len(list(self.library.iterdir())), 1)
        self.loader.assert_called_once_with("small", False)

    def test_silence_produces_empty_text_and_clear_status(self):
        self.source.write_bytes(b"silence")
        code, stdout, _ = self.execute(self.source)
        self.assertEqual(code, 0)
        self.assertIn("未识别到语音", stdout)
        [result] = self.library.iterdir()
        for name in ("video.transcript.txt", "video.srt"):
            self.assertEqual((result / name).read_bytes(), b"")
        data = json.loads((result / "video.transcript.json").read_text(encoding="utf-8"))
        self.assertTrue(data["no_transcribed_speech"])

    def test_write_error_leaves_no_half_finished_result(self):
        with patch.object(transcribe, "write_json", side_effect=PermissionError()):
            code, _, stderr = self.execute(self.source)
        self.assertEqual(code, 1)
        self.assertIn("权限", stderr)
        self.assertEqual(list(self.library.iterdir()), [])

    def test_rejects_invalid_manifest_and_abbreviated_network_flag(self):
        for text in ("not json", "[]", "{}", '[""]', "[22]"):
            self.manifest.write_text(text, encoding="utf-8")
            self.assertEqual(self.execute("--manifest", self.manifest)[0], 2)
            self.loader.assert_not_called()
        self.assertEqual(self.execute(self.source, "--down")[0], 2)
        self.loader.assert_not_called()

    def test_offline_missing_cache_and_explicit_download(self):
        download = Mock(side_effect=OSError("cache miss"))
        factory = Mock(return_value=self.model)
        modules = {
            "faster_whisper": SimpleNamespace(WhisperModel=factory, __version__="test"),
            "faster_whisper.utils": SimpleNamespace(download_model=download),
        }
        with patch.dict(sys.modules, modules), patch.dict(os.environ):
            with self.assertRaisesRegex(transcribe.SetupError, "未缓存"):
                transcribe.load_model("small", False)
            self.assertEqual(os.environ["HF_HUB_OFFLINE"], "1")
            download.assert_called_once_with("small", local_files_only=True)
            factory.assert_not_called()
            os.environ.pop("HF_HUB_OFFLINE")
            download.side_effect = None
            download.return_value = self.base
            for name in ("model.bin", "config.json", "tokenizer.json"):
                (self.base / name).touch()
            self.assertEqual(transcribe.load_model("tiny", True), (self.model, "test"))
            download.assert_called_with("tiny", local_files_only=False)
            factory.assert_called_once_with(str(self.base), device="cpu", compute_type="int8",
                                            local_files_only=True)
            download.reset_mock()
            self.assertEqual(transcribe.load_model(str(self.base), False), (self.model, "test"))
            (self.base / "tokenizer.json").unlink()
            with self.assertRaisesRegex(transcribe.SetupError, "tokenizer.json"):
                transcribe.load_model(str(self.base), False)
            download.assert_not_called()

    def test_cli_uses_utf8_and_nonzero_status_for_missing_source(self):
        command = [sys.executable, transcribe.__file__, str(self.base / "缺失.mp4"), "--output", str(self.output)]
        result = subprocess.run(command, capture_output=True, encoding="utf-8", timeout=10)
        self.assertEqual(result.returncode, 1)
        self.assertIn("已完成 0/1 条", result.stdout)
        self.assertIn("转写失败 缺失.mp4", result.stderr)


if __name__ == "__main__":
    unittest.main()
