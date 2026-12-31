"""Local CPU transcription for the Windows desktop application and command line."""

from __future__ import annotations

import argparse
import hashlib
import json
import os
import re
import sys
import tempfile
from datetime import datetime, timezone
from pathlib import Path
from time import monotonic
from uuid import uuid4


MODELS = ("tiny", "small", "medium", "large-v3")


class SetupError(Exception):
    """A problem that prevents the entire batch from starting."""


class Parser(argparse.ArgumentParser):
    def error(self, message):
        raise SetupError(f"参数有误，运行 --help 查看用法。{message}")


def arguments(argv):
    parser = Parser(description="在本机转写视频，输出文字、SRT 字幕和 JSON。", allow_abbrev=False)
    parser.add_argument("videos", nargs="*", metavar="视频路径")
    parser.add_argument("--manifest", type=Path, help="UTF-8 JSON 路径数组，相对路径从清单目录起算")
    parser.add_argument("--output", required=True, type=Path, help="结果根目录")
    parser.add_argument("--model", default="small", help="tiny、small、medium、large-v3 或本地模型目录")
    parser.add_argument("--prompt", default="", help="可选的专业词汇或识别提示")
    parser.add_argument("--download", action="store_true", help="允许联网准备所选模型，默认仅使用本地文件")
    args = parser.parse_intermixed_args(argv)
    files = [Path(name) for name in args.videos]
    if args.manifest:
        try:
            items = json.loads(args.manifest.read_text(encoding="utf-8-sig"))
        except (OSError, ValueError) as exc:
            raise SetupError("无法读取清单，请检查文件路径和 UTF-8 JSON 格式。") from exc
        if not isinstance(items, list) or not items or any(
            not isinstance(item, str) or not item.strip() or re.search(r"[\r\n\0]", item)
            for item in items
        ):
            raise SetupError("清单应为非空的视频路径字符串数组。")
        files.extend(args.manifest.parent / name for name in items)
    if not files:
        raise SetupError("请提供视频路径或 --manifest 清单。")
    return args, files


def load_model(name: str, download: bool):
    # Set the offline policy before importing the model and Hugging Face libraries.
    os.environ["HF_HUB_DISABLE_TELEMETRY"] = "1"
    os.environ["HF_HUB_DISABLE_PROGRESS_BARS"] = "1"
    if not download:
        os.environ["HF_HUB_OFFLINE"] = "1"
    try:
        from faster_whisper import WhisperModel, __version__
        from faster_whisper.utils import download_model
    except (ImportError, OSError) as exc:
        raise SetupError("缺少转写依赖，请安装 tools/transcribe/requirements.txt。") from exc

    if name in MODELS:
        try:
            directory = Path(download_model(name, local_files_only=not download))
        except Exception as exc:
            if not download:
                raise SetupError(f"本地未缓存 {name} 模型，请指定模型目录，或添加 --download 下载。") from exc
            raise SetupError(f"下载 {name} 模型失败，请检查网络、缓存目录和磁盘空间。") from exc
    else:
        directory = Path(name).expanduser()
        if not name.strip() or not directory.is_dir():
            raise SetupError("模型目录不存在，请指定本地目录或 tiny、small、medium、large-v3。")

    # A missing tokenizer can trigger an implicit remote fallback in faster-whisper.
    for required in ("model.bin", "config.json", "tokenizer.json"):
        if not (directory / required).is_file():
            raise SetupError(f"模型不完整，缺少 {required}。请重新准备模型或指定完整的模型目录。")
    try:
        model = WhisperModel(str(directory), device="cpu", compute_type="int8", local_files_only=True)
    except Exception as exc:
        raise SetupError("加载模型失败，请检查 CTranslate2 模型格式和可用内存。") from exc
    return model, __version__


def timestamp(milliseconds: int) -> str:
    minutes, remainder = divmod(milliseconds, 60_000)
    hours, minutes = divmod(minutes, 60)
    seconds, millis = divmod(remainder, 1000)
    return f"{hours:02}:{minutes:02}:{seconds:02},{millis:03}"


def render(raw_segments):
    segments, subtitles = [], []
    for segment in raw_segments:
        text = " ".join(segment.text.splitlines()).strip()
        if not text:
            continue
        number = len(segments) + 1
        start = max(0, round(segment.start * 1000))
        end = max(start + 1, round(segment.end * 1000))
        entry = {"id": number, "start": start / 1000, "end": end / 1000, "text": text}
        for key in ("avg_logprob", "no_speech_prob"):
            value = getattr(segment, key, None)
            if value is not None:
                entry[key] = float(value)
        segments.append(entry)
        subtitles.append(f"{number}\n{timestamp(start)} --> {timestamp(end)}\n{text}\n\n")
    return segments, "".join(subtitles)


def write_json(file: Path, data: dict):
    file.write_text(json.dumps(data, ensure_ascii=False, indent=2, allow_nan=False) + "\n", encoding="utf-8")


def transcribe_one(source: Path, library: Path, model, version: str, args) -> tuple[Path, bool]:
    start = monotonic()
    before = source.stat()
    digest = hashlib.sha256()
    with source.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(block)
        stream.seek(0)
        raw, info = model.transcribe(stream, initial_prompt=args.prompt or None, vad_filter=True)
        segments, srt = render(raw)
    after = source.stat()
    if (not os.path.samestat(before, after) or before.st_size != after.st_size
            or before.st_mtime_ns != after.st_mtime_ns):
        raise ValueError("转写期间文件发生变化，请重新转写。")

    identifier = uuid4().hex
    stem = re.sub(r'[<>:"/\\|?*\x00-\x1f]', "_", source.stem)[:72].rstrip(". ") or "视频"
    folder = library / f"{stem}_{identifier[:12]}"
    metadata = {
        "id": identifier, "title": source.stem, "original_filename": source.name,
        "sha256": digest.hexdigest(), "source_path": str(source),
        "duration": float(info.duration), "folder_rel": str(Path(library.name) / folder.name),
    }
    result = {
        "schema_version": 1, "automatic_transcription": True, "human_reviewed": False,
        "source": {"path": str(source), "size_bytes": before.st_size, "mtime_ns": before.st_mtime_ns},
        "engine": "faster-whisper", "engine_version": version, "model": args.model,
        "device": "cpu", "compute_type": "int8", "language": info.language, "vad_filter": True,
        "duration_seconds": float(info.duration), "speech_duration_seconds": float(info.duration_after_vad),
        "completed_at": datetime.now(timezone.utc).isoformat(), "elapsed_seconds": round(monotonic() - start, 3),
        "status": "completed", "no_transcribed_speech": not segments, "segments": segments,
    }
    # Publish the folder only after all four files are complete. Preserve older runs.
    with tempfile.TemporaryDirectory(prefix=".transcribe-", dir=library) as temporary:
        work = Path(temporary) / "result"
        work.mkdir()
        text = "".join(entry["text"] + "\n" for entry in segments)
        (work / "video.transcript.txt").write_text(text, encoding="utf-8")
        (work / "video.srt").write_text(srt, encoding="utf-8")
        write_json(work / "video.transcript.json", result)
        write_json(work / "studio.metadata.json", metadata)
        if folder.exists():
            raise FileExistsError("结果目录已存在，请重试。")
        work.rename(folder)
    return folder, bool(segments)


def error_message(error: Exception) -> str:
    if isinstance(error, FileNotFoundError):
        return "文件不存在或已被移动。"
    if isinstance(error, PermissionError):
        return "无法读取原片或写入结果，请检查权限。"
    if isinstance(error, IndexError):
        return "未找到音轨，请检查原片。"
    detail = " ".join(str(error).split())[:140]
    return detail or "请检查媒体格式及可用磁盘空间。"


def run(argv=None) -> int:
    try:
        args, sources = arguments(argv)
        library = args.output.resolve() / "本地导入"
        library.mkdir(parents=True, exist_ok=True)
        successful = 0
        model = None
        for number, path in enumerate(sources, 1):
            prefix = f"[{number}/{len(sources)}]"
            try:
                source = path.resolve()
                if not source.is_file():
                    raise FileNotFoundError()
                if model is None:
                    print("正在准备本地语音识别模型…", flush=True)
                    model, version = load_model(args.model, args.download)
                print(f"{prefix} 正在转写 {source.name}", flush=True)
                folder, speech = transcribe_one(source, library, model, version, args)
                successful += 1
                status = "完成" if speech else "未识别到语音"
                print(f"{prefix} {status}  {folder}", flush=True)
            except SetupError:
                raise
            except Exception as exc:
                print(f"{prefix} 转写失败 {path.name}  {error_message(exc)}", file=sys.stderr, flush=True)
        print(f"已完成 {successful}/{len(sources)} 条。", flush=True)
        return 0 if successful == len(sources) else 1
    except (SetupError, OSError, ValueError) as exc:
        print(f"无法启动转写  {error_message(exc)}", file=sys.stderr, flush=True)
        return 2


if __name__ == "__main__":
    for output in (sys.stdout, sys.stderr):
        output.reconfigure(encoding="utf-8", errors="replace", line_buffering=True)
    sys.exit(run())
