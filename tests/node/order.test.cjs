'use strict';

const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const os = require('node:os');
const { createHash } = require('node:crypto');
const { execFileSync } = require('node:child_process');
const cli = require.resolve('../../tools/transcript-order/order.cjs');
const { exportBatch, findBatch, libraryPath } = require(cli);

function fixture(t) {
  const temp = fs.realpathSync(os.tmpdir());
  const root = fs.mkdtempSync(path.join(temp, 'order-test-'));
  t.after(() => {
    const target = fs.realpathSync(root);
    assert.equal(path.dirname(target), temp);
    assert.match(path.basename(target), /^order-test-[a-zA-Z0-9]{6}$/);
    fs.rmSync(target, { recursive: true });
  });
  const workspace = path.join(root, '批次列表');
  const library = path.join(root, '文案输出', '本地导入');
  const output = path.join(root, '新结果');
  const orderFile = path.join(workspace, '批次_20261229081205997', 'order.json');
  function save(file, text) {
    fs.mkdirSync(path.dirname(file), { recursive: true });
    fs.writeFileSync(file, text);
    return file;
  }
  function order(files) {
    save(orderFile, '\ufeff' + JSON.stringify(files));
  }
  function add(id, file, body, source = file) {
    const hash = createHash('sha256').update(fs.readFileSync(file)).digest('hex').toUpperCase();
    save(path.join(library, id, 'studio.metadata.json'), '\ufeff' +
      JSON.stringify({ sha256: hash, source_path: source }));
    save(path.join(library, id, 'video.transcript.txt'), '\ufeff' + body);
  }
  return { root, workspace, library, output, orderFile, save, order, add };
}

test('旧顺序文件保留原编号，区分同名原片，导出带 BOM 的 UTF-8，重复导出不覆盖', t => {
  const f = fixture(t);
  const a = f.save(path.join(f.root, '甲', '镜头🎥.mp4'), 'first');
  const b = f.save(path.join(f.root, '乙', '镜头🎥.mp4'), Buffer.alloc(1024 * 1024 + 5, 123));
  f.order([path.relative(path.dirname(f.orderFile), b), a]);
  f.add('1', a, '第一段');
  f.add('2', b, '第二段\r\n保留换行');
  const original = fs.readFileSync(f.orderFile);
  const { directory, exported, total } = exportBatch(f);
  assert.equal(exported, 2);
  assert.equal(total, 2);
  assert.equal(fs.readFileSync(path.join(directory, '0001_镜头🎥.txt'), 'utf8'), '\ufeff第二段\r\n保留换行');
  assert.equal(fs.readFileSync(path.join(directory, '0002_镜头🎥.txt'), 'utf8'), '\ufeff第一段');
  assert.notEqual(exportBatch(f).directory, directory);
  assert.deepEqual(fs.readFileSync(f.orderFile), original);
  assert.deepEqual(fs.readdirSync(path.dirname(f.orderFile)), ['order.json']);
  assert.equal(fs.readFileSync(a, 'utf8'), 'first');
});

test('同一内容有多份文案时优先原路径，歧义、未转写和原片缺失保留对应序号', t => {
  const f = fixture(t);
  const a = f.save(path.join(f.root, '一.mp4'), 'same');
  const b = f.save(path.join(f.root, '二.mp4'), 'same');
  const c = f.save(path.join(f.root, '三.mp4'), 'same');
  const pending = f.save(path.join(f.root, '待转写.mp4'), 'pending');
  f.order([c, pending, path.join(f.root, '缺失.mp4'), b]);
  f.add('1', a, '甲');
  f.add('2', b, '乙');
  f.add('3', b, '乙');
  f.add('4', pending, '   ');
  f.save(path.join(f.library, '错误', 'studio.metadata.json'), '{');
  f.save(path.join(f.library, '错误', 'video.transcript.txt'), '无效数据');
  const warnings = [];
  const { directory, exported } = exportBatch({ ...f, warn: warning => warnings.push(warning) });
  assert.equal(exported, 1);
  assert.equal(warnings.length, 1);
  const lines = fs.readFileSync(path.join(directory, '对照清单.txt'), 'utf8').split('\r\n');
  assert.match(lines[0], /0001  多份文案待核对/);
  assert.match(lines[1], /0002  未找到文案/);
  assert.match(lines[2], /0003  原片无法读取/);
  assert.equal(fs.readFileSync(path.join(directory, '0004_二.txt'), 'utf8'), '\ufeff乙');
});

test('读取原配置中的相对目录，调用命令行自动选择最新完整批次', t => {
  const f = fixture(t);
  const file = f.save(path.join(f.root, '已改名.mp4'), 'video');
  f.order([file]);
  f.add('1', file, '原文件已改名', path.join(f.root, '旧名.mp4'));
  f.save(path.join(f.workspace, '批次_20261229081117060', 'order.json'), '[]');
  fs.mkdirSync(path.join(f.workspace, '批次_20261229081205998'));
  const config = path.join(f.root, 'com.yingji.transcript', 'data', 'config.json');
  f.save(config, '\ufeff' + JSON.stringify({ output_dir: path.relative(path.dirname(config), path.dirname(f.library)) }));
  assert.equal(libraryPath({ config }), f.library);
  assert.equal(libraryPath({ library: f.library }), f.library);
  assert.equal(findBatch(undefined, f.workspace), f.orderFile);
  assert.equal(findBatch(path.dirname(f.orderFile), f.workspace), f.orderFile);
  const message = execFileSync(process.execPath, [cli, 'export', '--workspace', f.workspace, '--output', f.output], {
    cwd: f.root, encoding: 'utf8', env: { ...process.env, LOCALAPPDATA: f.root, YINGJI_DATA_DIR: '' }
  });
  assert.match(message, /已导出 1 \/ 1/);
  assert.equal(fs.readdirSync(f.output).length, 1);
});

test('默认使用桌面端上次成功转写的目录', t => {
  const f = fixture(t);
  const video = f.save(path.join(f.root, '本地片段.mp4'), 'video');
  f.order([video]);
  f.add('a', video, '上次转写结果');
  const app = path.join(f.root, 'Yingji', 'Douyin');
  f.save(path.join(app, 'library.txt'), '\ufeff' + f.library);
  const message = execFileSync(process.execPath, [cli, 'export', '--workspace', f.workspace], {
    cwd: f.root, encoding: 'utf8', env: { ...process.env, LOCALAPPDATA: f.root, YINGJI_DATA_DIR: app }
  });
  assert.match(message, /已导出 1 \/ 1/);
});

test('无效顺序文件或缺失转写目录提前报错且不写入结果', t => {
  const f = fixture(t);
  f.order(['']);
  assert.throws(() => exportBatch(f), /非空的视频路径数组/);
  f.order(['原片.mp4']);
  assert.throws(() => exportBatch(f), /找不到转写目录/);
  assert.equal(fs.existsSync(f.output), false);
});
