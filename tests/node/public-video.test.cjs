'use strict'

const { test } = require('node:test')
const assert = require('node:assert/strict')
const { spawnSync } = require('node:child_process')
const fs = require('node:fs/promises')
const path = require('node:path')
const os = require('node:os')
const script = require.resolve('../../src/Douyin.Desktop/Scripts/public-video.cjs')
const stage = require(script)

const id = '7300000000000000001'
const owner = 'example-owner_01'
const title = '示例标题 } [ " ]'
const link = 'https://video.douyinvod.com/sample.mp4'
const item = {
  desc: '  ' + title + '  ',
  author: { nickname: '示例作者', sec_uid: owner },
  aweme_id: id,
  music: { author: '示例作者' },
  video: { play_addr: { url_list: [link] } }
}

function page(overrides = {}) {
  const videoInfoRes = { item_list: [{ aweme_id: '7300000000000000002' }, { ...item, ...overrides }] }
  const data = JSON.stringify({ loaderData: { layout: null, page: { videoInfoRes } } }, null, 2)
  return '<script>ignored()</script><script>\nwindow._ROUTER_DATA = \n' + data + ';\n</script>'
}

function box(type, ...contents) {
  const bytes = Buffer.concat([Buffer.alloc(8), ...contents])
  bytes.writeUInt32BE(bytes.length)
  bytes.write(type, 4, 'ascii')
  return bytes
}

function sample(track = 'vide') {
  const handler = box('hdlr', Buffer.alloc(8), Buffer.from(track))
  return Buffer.concat([
    box('ftyp', Buffer.from('isom'), Buffer.alloc(4)),
    box('moov', box('trak', box('mdia', handler))),
    box('mdat', Buffer.from('vide'))
  ])
}

async function fixture(t, ...replies) {
  const dir = await fs.mkdtemp(path.join(os.tmpdir(), 'yingji-video-'))
  t.after(() => fs.rm(dir, { recursive: true, force: true }))
  const requests = [], delays = []
  const output = path.join(dir, id + '.mp4')
  const options = {
    sleep: async ms => { delays.push(ms) },
    fetch: async (url, { redirect, signal }) => {
      assert.equal(redirect, 'manual')
      assert.ok(signal instanceof AbortSignal)
      requests.push(url)
      assert.ok(replies.length > 0, 'unexpected request')
      const reply = replies.shift()
      if (reply instanceof Error) throw reply
      return reply instanceof Response ? reply : new Response(reply)
    }
  }
  return { dir, requests, delays, output, run: () => stage(id, owner, dir, options) }
}

test('parses reordered router JSON, checks redirects and publishes an MP4/title pair', async t => {
  const f = await fixture(t, page(), Response.redirect('https://media.douyinvod.com/file'), sample())
  assert.equal(await f.run(), title)
  assert.deepEqual(f.requests, ['https://www.iesdouyin.com/share/video/' + id + '/', link,
    'https://media.douyinvod.com/file'])
  assert.deepEqual(await fs.readFile(f.output), sample())
  assert.equal(await fs.readFile(f.output + '.title', 'utf8'), title)
  assert.equal((await fs.readdir(f.dir)).length, 2)
})

test('rejects wrong ID, owner, independent music and disabled downloads before fetching media', async t => {
  for (const [overrides, expected] of [
    [{ aweme_id: '7300000000000000003' }, /目标作品/],
    [{ author: { sec_uid: 'other' } }, /作者未核实/],
    [{ music: { author: 'other' } }, /独立配乐/],
    [{ aweme_control: { can_download: false } }, /不允许下载/],
    [{ desc: ' ' }, /标题/],
    [{ video: { play_addr: { url_list: ['https://douyin.com.example.net/'] } } }, /地址/]
  ]) {
    const f = await fixture(t, page(overrides))
    await assert.rejects(f.run, expected)
    assert.equal(f.requests.length, 1)
  }
})

test('refuses untrusted or insecure redirect destinations without contacting them', async t => {
  for (const address of ['https://evil.test/a', 'http://douyin.com/a', 'https://a@douyin.com/a']) {
    const f = await fixture(t, page(), Response.redirect(address))
    await assert.rejects(f.run, /地址/)
    assert.equal(f.requests.length, 2)
    assert.deepEqual(await fs.readdir(f.dir), [])
  }
})

test('never retries HTTP refusals or rate limits', async t => {
  for (const status of [401, 403, 429]) {
    const f = await fixture(t, page(), new Response('blocked', { status }))
    await assert.rejects(f.run, new RegExp('HTTP ' + status))
    assert.equal(f.requests.length, 2)
    assert.deepEqual(f.delays, [])
    assert.deepEqual(await fs.readdir(f.dir), [])
  }
})

test('retries transient failures with bounded backoff and replaces truncated temporary data', async t => {
  const truncated = new Response(Buffer.alloc(192), { headers: { 'content-length': '2048' } })
  const f = await fixture(t, new TypeError('fetch failed'), new Response(null, { status: 503 }),
    page(), truncated, sample())
  assert.equal(await f.run(), title)
  assert.deepEqual(f.delays, [750, 1500, 750])
  assert.deepEqual(await fs.readFile(f.output), sample())
})

test('stops after three attempts for repeated server errors', async t => {
  const f = await fixture(t, ...[1, 2, 3].map(() => new Response(null, { status: 500 })))
  await assert.rejects(f.run, /HTTP 500/)
  assert.equal(f.requests.length, 3)
  assert.deepEqual(f.delays, [750, 1500])
})

test('rejects oversize, truncated and audio-only media without leaving artifacts', async t => {
  for (const reply of [
    new Response('body', { headers: { 'content-length': String(512 * 1024 * 1024 + 1) } }),
    sample().subarray(0, -3),
    sample('soun'),
    '<html>not a video</html>'
  ]) {
    const f = await fixture(t, page(), reply)
    await assert.rejects(f.run, /512 MB|MP4/)
    assert.deepEqual(await fs.readdir(f.dir), [])
  }
})

test('preserves conflicting staged files and rolls back only this attempt', async t => {
  for (const suffix of ['', '.title']) {
    const f = await fixture(t, page(), sample())
    await fs.writeFile(f.output + suffix, 'preserve')
    await assert.rejects(f.run, { code: 'EEXIST' })
    assert.equal(await fs.readFile(f.output + suffix, 'utf8'), 'preserve')
    assert.equal((await fs.readdir(f.dir)).length, 1)
  }
})

test('embedded stdin CLI reports invalid input in one line and exits nonzero', async () => {
  const result = spawnSync(process.execPath, ['-', 'invalid', owner, '.'], {
    input: await fs.readFile(script), encoding: 'utf8', timeout: 5_000
  })
  assert.equal(result.status, 1)
  assert.match(result.stderr.trim(), /^作品编号、作者或临时目录无效$/)
  assert.equal(result.stdout, '')
})
