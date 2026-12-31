'use strict';

const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const { createHash } = require('node:crypto');
const { spawnSync } = require('node:child_process');
const { parseArgs } = require('node:util');

const dataRoot = path.join(process.env.LOCALAPPDATA || path.join(os.homedir(), 'AppData', 'Local'),
  'com.yingji.transcript');
const readText = file => fs.readFileSync(file, 'utf8').replace(/^\uFEFF/, '');
const readJson = file => JSON.parse(readText(file));
const number = index => String(index + 1).padStart(4, '0');
const writeNew = (file, text) => fs.writeFileSync(file, text, { flag: 'wx' });
const writeLines = (file, lines) => writeNew(file, '\ufeff' + lines.join('\r\n'));

function libraryPath({ library, config }) {
  if (library) return path.resolve(library);
  const app = process.env.YINGJI_DATA_DIR || path.join(path.dirname(dataRoot), 'Yingji', 'Douyin');
  const recent = path.join(app, 'library.txt');
  if (!config && fs.existsSync(recent)) {
    const directory = readText(recent).trim();
    if (path.isAbsolute(directory) && fs.existsSync(directory) && fs.statSync(directory).isDirectory()) {
      return directory;
    }
  }
  const file = config ? path.resolve(config) : path.join(dataRoot, 'data', 'config.json');
  const settings = config || fs.existsSync(file) ? readJson(file) : {};
  const output = settings.output_dir || 'output';
  return path.resolve(path.dirname(file), output, '本地导入');
}

function findBatch(batch, workspace) {
  if (batch) {
    const location = fs.existsSync(batch) ? path.resolve(batch) : path.resolve(workspace, batch);
    return fs.statSync(location).isDirectory() ? path.join(location, 'order.json') : location;
  }
  const names = fs.existsSync(workspace) ? fs.readdirSync(workspace) : [];
  const latest = names.filter(name => /^批次_\d+$/.test(name) &&
    fs.existsSync(path.join(workspace, name, 'order.json'))).sort().pop();
  if (!latest) throw Error('尚无批次。请先记录顺序，或指定已有的批次目录。');
  return path.join(workspace, latest, 'order.json');
}

function capture(workspace) {
  const view = path.join(__dirname, 'bin', 'View.exe');
  if (!fs.existsSync(view)) throw Error('请先运行 tools/transcript-order/build.ps1 生成 View.exe。');
  const result = spawnSync(view, [], {
    stdio: ['inherit', 'pipe', 'inherit'], encoding: 'utf8', maxBuffer: 32 * 1024 * 1024
  });
  if (result.error) throw result.error;
  if (result.status !== 0) throw Error('未记录顺序。');
  const paths = result.stdout.split(/\r?\n/).filter(Boolean);
  if (!paths.length || !paths.every(file => path.isAbsolute(file) && fs.statSync(file).isFile())) {
    throw Error('视频列表发生变化，请重新记录。');
  }
  fs.mkdirSync(workspace, { recursive: true });
  const directory = path.join(workspace, '批次_' + new Date().toISOString().replace(/\D/g, ''));
  fs.mkdirSync(directory);
  writeLines(path.join(directory, '原片顺序.txt'), paths.map((file, i) => number(i) + '  ' + file));
  writeNew(path.join(directory, 'order.json'), JSON.stringify(paths, null, 2));
  return directory;
}

function sourceKey(file) {
  if (typeof file !== 'string' || !file) return '';
  const key = path.normalize(file);
  return process.platform === 'win32' ? key.toLowerCase() : key;
}

function indexLibrary(library, warn) {
  if (!fs.existsSync(library)) throw Error('找不到转写目录 ' + library + '，可用 --library 指定。');
  const byHash = new Map();
  for (const entry of fs.readdirSync(library, { withFileTypes: true })) {
    if (!entry.isDirectory()) continue;
    const directory = path.join(library, entry.name);
    const meta = path.join(directory, 'studio.metadata.json');
    const text = path.join(directory, 'video.transcript.txt');
    if (!fs.existsSync(meta) || !fs.existsSync(text)) continue;
    try {
      const record = readJson(meta);
      if (!/^[a-f\d]{64}$/i.test(record.sha256)) throw Error('缺少有效的 SHA-256');
      const body = readText(text).trim();
      if (!body) continue;
      const hash = record.sha256.toLowerCase();
      if (!byHash.has(hash)) byHash.set(hash, []);
      byHash.get(hash).push({ source: sourceKey(record.source_path), body });
    } catch (error) {
      warn('跳过无法读取的转写记录 ' + directory + '  ' + error.message);
    }
  }
  return byHash;
}

function fileHash(file, buffer) {
  const handle = fs.openSync(file, 'r');
  try {
    const before = fs.fstatSync(handle);
    if (!before.isFile()) throw Error('原片不是普通文件');
    const hash = createHash('sha256');
    let length;
    while ((length = fs.readSync(handle, buffer, 0, buffer.length, null)) > 0) {
      hash.update(buffer.subarray(0, length));
    }
    const after = fs.fstatSync(handle);
    if (before.size !== after.size || before.mtimeMs !== after.mtimeMs) {
      throw Error('原片在读取期间发生变化');
    }
    return hash.digest('hex');
  } finally {
    fs.closeSync(handle);
  }
}

function exportBatch({ orderFile, library, output, warn = console.warn }) {
  const files = readJson(orderFile);
  if (!Array.isArray(files) || !files.length || files.some(file =>
    typeof file !== 'string' || !file.trim() || /[\r\n\0]/.test(file))) {
    throw Error('顺序文件应为非空的视频路径数组。');
  }
  const byHash = indexLibrary(library, warn);
  fs.mkdirSync(output, { recursive: true });
  const directory = fs.mkdtempSync(path.join(output, '结果_' + Date.now() + '_'));
  const buffer = Buffer.allocUnsafe(1024 * 1024);
  let exported = 0;
  const lines = files.map((file, index) => {
    const id = number(index);
    const source = path.resolve(path.dirname(orderFile), file);
    let hash;
    try {
      hash = fileHash(source, buffer);
    } catch {
      return id + '  原片无法读取  ' + source;
    }
    const matches = byHash.get(hash) || [];
    const key = sourceKey(source);
    const exact = matches.filter(record => record.source === key);
    const bodies = new Set((exact.length ? exact : matches).map(record => record.body));
    if (!bodies.size) return id + '  未找到文案  ' + source;
    if (bodies.size > 1) return id + '  多份文案待核对  ' + source;
    const stem = path.parse(source).name.slice(0, Math.max(8, 220 - directory.length))
      .replace(/[\uD800-\uDBFF]$/, '');
    const name = id + '_' + stem + '.txt';
    writeNew(path.join(directory, name), '\ufeff' + bodies.values().next().value);
    exported++;
    return id + '  ' + name + '  ←  ' + source;
  });
  writeLines(path.join(directory, '对照清单.txt'), lines);
  return { directory, exported, total: files.length };
}

function main(args) {
  const { values, positionals } = parseArgs({
    args, allowPositionals: true,
    options: {
      workspace: { type: 'string' }, library: { type: 'string' },
      config: { type: 'string' }, output: { type: 'string' },
      help: { type: 'boolean', short: 'h' }
    }
  });
  if (values.help) {
    console.log('node order.cjs capture [--workspace 批次目录]\n' +
      'node order.cjs export [批次或顺序文件] [--workspace 批次目录] [--library 本地导入目录 | --config 配置文件] [--output 结果父目录]');
    return;
  }
  const workspace = path.resolve(values.workspace || path.join(dataRoot, 'order'));
  if (positionals[0] === 'capture') {
    if (positionals.length > 1 || values.output || values.config || values.library) {
      throw Error('记录顺序时仅可指定 --workspace。');
    }
    console.log('顺序已记录到 ' + capture(workspace));
    return;
  }
  // 兼容旧的无参数调用和直接传批次目录的调用方式。
  if (positionals[0] === 'export') positionals.shift();
  if (positionals.length > 1 || (values.config && values.library)) throw Error('参数有误，请使用 --help 查看用法。');
  const result = exportBatch({
    orderFile: findBatch(positionals[0], workspace),
    library: libraryPath(values),
    output: path.resolve(values.output || workspace)
  });
  console.log('已导出 ' + result.exported + ' / ' + result.total + ' 条，详见 ' + path.join(result.directory, '对照清单.txt'));
}

if (require.main === module) {
  try {
    main(process.argv.slice(2));
  } catch (error) {
    console.error(error.message);
    process.exitCode = 1;
  }
}

module.exports = { exportBatch, libraryPath, findBatch };
