'use strict'

// Embedded in Douyin.Desktop and also usable as a standalone CommonJS module.
const fs = require('node:fs/promises')
const path = require('node:path')
const { setTimeout: delay } = require('node:timers/promises')

const PAGE_LIMIT = 4 * 1024 * 1024
const VIDEO_LIMIT = 512 * 1024 * 1024
const TIME_LIMIT = 120_000
const TRANSIENT = new Set([408, 500, 502, 503, 504])

class ExtractionError extends Error {
  constructor(message, retry = false) {
    super(message)
    this.retry = retry
  }
}

function allowedUrl(address, base) {
  let url
  try { url = new URL(address, base) } catch { throw new ExtractionError('视频地址无效') }
  if (url.protocol !== 'https:' || url.username || url.password || url.port ||
      !/(^|\.)(snssdk|douyin|douyinvod|iesdouyin)\.com$/.test(url.hostname)) {
    throw new ExtractionError('非受支持的公开视频地址')
  }
  return url.href
}

// Check redirects as well as the original address. Never retry a refusal.
async function openResponse(address, fetch, signal) {
  let url = allowedUrl(address)
  for (let hop = 0; hop <= 5; hop++) {
    const response = await fetch(url, { signal, redirect: 'manual' })
    if (response.status === 200 && response.body) return response
    await response.body?.cancel().catch(() => {})
    const status = response.status
    if ([301, 302, 303, 307, 308].includes(status)) {
      const location = response.headers.get('location')
      if (!location) throw new ExtractionError('缺少跳转地址')
      url = allowedUrl(location, url)
      continue
    }
    if (status === 401 || status === 403) throw new ExtractionError('服务器拒绝访问 (HTTP ' + status + ')')
    if (status === 429) throw new ExtractionError('请求过于频繁，请稍后再试 (HTTP 429)')
    throw new ExtractionError('服务器响应异常 (HTTP ' + status + ')', TRANSIENT.has(status))
  }
  throw new ExtractionError('页面跳转次数过多')
}

async function request(url, limit, consume, context) {
  for (let attempt = 0; attempt < 3; attempt++) {
    const remaining = context.deadline - Date.now()
    if (remaining <= 0) throw new ExtractionError('提取超时，请稍后重试')
    const signal = AbortSignal.timeout(Math.min(remaining, limit === PAGE_LIMIT ? 15_000 : 60_000))
    let response
    try {
      response = await openResponse(url, context.fetch, signal)
      const size = Number(response.headers.get('content-length'))
      const tooLarge = limit === PAGE_LIMIT ? '分享页过大' : '视频超过 512 MB'
      if (size > limit) throw new ExtractionError(tooLarge)
      async function *chunks() {
        let total = 0
        for await (const chunk of response.body) {
          total += chunk.length
          if (total > limit) throw new ExtractionError(tooLarge)
          yield chunk
        }
        if (size && !response.headers.has('content-encoding') && size !== total) {
          throw new ExtractionError('传输中断，请重试', true)
        }
      }
      return await consume(chunks())
    } catch (error) {
      await response?.body?.cancel().catch(() => {})
      let failure = error
      if (signal.aborted) failure = new ExtractionError('请求超时，请重试', true)
      else if (error instanceof TypeError) failure = new ExtractionError('网络连接失败，请重试', true)
      if (!failure.retry || attempt === 2) throw failure
      await context.sleep(Math.min(750 * (2 ** attempt), Math.max(0, context.deadline - Date.now())))
    }
  }
}

// Parse serialized data only. Do not execute JavaScript from the share page.
function findItem(page, id) {
  const scripts = /<script\b([^>]*)>([\s\S]*?)<\/script\s*>/gi
  for (const [, attributes, body] of page.matchAll(scripts)) {
    const router = /^\s*;?\s*window\._ROUTER_DATA\s*=\s*/.exec(body)
    if (!router && !/\btype\s*=\s*["']application\/json["']/i.test(attributes)) continue
    let data
    try { data = JSON.parse(body.slice(router?.[0].length || 0).trim().replace(/;$/, '')) }
    catch { continue }
    const candidates = [data, ...Object.values(data?.loaderData || {})]
    for (const candidate of candidates) {
      const items = candidate?.videoInfoRes?.item_list ?? candidate?.item_list
      if (!Array.isArray(items)) continue
      const match = items.find(item => item?.aweme_id === id)
      if (match) return match
    }
  }
  throw new ExtractionError('未读取到目标作品，请检查分享页')
}

function metadata(page, id, owner) {
  const item = findItem(page, id)
  if (item.author?.sec_uid !== owner) throw new ExtractionError('作者未核实')
  const title = typeof item.desc === 'string' && item.desc.trim()
  if (!title) throw new ExtractionError('未获取完整标题')
  const name = item.author.nickname
  const music = item.music
  if (music && (!name || (music.author !== name &&
      !(typeof music.title === 'string' && music.title.startsWith('@' + name + '创作的原声'))))) {
    throw new ExtractionError('独立配乐待确认')
  }
  if (item.prevent_download === true || item.aweme_control?.can_download === false) {
    throw new ExtractionError('此作品不允许下载')
  }
  const urls = item.video?.play_addr?.url_list
  if (!Array.isArray(urls) || !urls[0]) throw new ExtractionError('无公开视频')
  return { title, url: allowedUrl(urls[0]) }
}

// Read box headers in place. A "vide" string in arbitrary media data is not a video track.
async function validateMp4(file) {
  const handle = await fs.open(file, 'r')
  try {
    const { size } = await handle.stat()
    const buffer = Buffer.alloc(16)
    let count = 0, video = false, media = false
    const invalid = new ExtractionError('MP4 不完整或缺少视频轨道')
    async function boxes(start, end, parent) {
      for (let pos = start; pos < end;) {
        if (++count > 16_384 || end - pos < 8) throw invalid
        const length = Math.min(end - pos, 16)
        if ((await handle.read(buffer, 0, length, pos)).bytesRead !== length) throw invalid
        const type = buffer.toString('latin1', 4, 8)
        let bytes = buffer.readUInt32BE(0), header = 8
        if (bytes === 1) {
          if (length < 16) throw invalid
          header = 16
          bytes = Number(buffer.readBigUInt64BE(8))
        } else if (bytes === 0) bytes = end - pos
        if (bytes < header || bytes > end - pos) throw invalid
        if (!pos && (type !== 'ftyp' || bytes - header < 8)) throw new ExtractionError('非 MP4 文件')
        if (!parent && type === 'mdat' && bytes > header) media = true
        if ((!parent && type === 'moov') || (parent === 'moov' && type === 'trak') ||
            (parent === 'trak' && type === 'mdia')) {
          await boxes(pos + header, pos + bytes, type)
        } else if (parent === 'mdia' && type === 'hdlr' && bytes >= header + 12) {
          await handle.read(buffer, 0, 4, pos + header + 8)
          if (buffer.toString('latin1', 0, 4) === 'vide') video = true
        }
        pos += bytes
      }
    }
    await boxes(0, size, '')
    if (!media || !video) throw invalid
  } finally {
    await handle.close()
  }
}

async function publish(source, target) {
  try {
    await fs.link(source, target)
  } catch (error) {
    if (!['EPERM', 'ENOSYS', 'ENOTSUP', 'EOPNOTSUPP'].includes(error.code)) throw error
    // Filesystems without hard links still need exclusive creation.
    await fs.copyFile(source, target, fs.constants.COPYFILE_EXCL)
  }
}

async function stage(id, owner, dir, options = {}) {
  if (!/^\d{15,22}$/.test(id) || !/^[\w-]+$/.test(owner || '') || !dir) {
    throw new ExtractionError('作品编号、作者或临时目录无效')
  }
  const context = {
    fetch: options.fetch || globalThis.fetch,
    sleep: options.sleep || delay,
    deadline: Date.now() + TIME_LIMIT
  }
  if (!context.fetch) throw new ExtractionError('需要 Node.js 18 或更高版本')
  const page = await request('https://www.iesdouyin.com/share/video/' + id + '/', PAGE_LIMIT,
    async chunks => {
      const buffers = []
      for await (const chunk of chunks) buffers.push(chunk)
      return Buffer.concat(buffers).toString('utf8')
    }, context)
  const { title, url } = metadata(page, id, owner)
  await fs.mkdir(dir, { recursive: true })
  const temp = await fs.mkdtemp(path.join(dir, '.' + id + '-'))
  const part = path.join(temp, 'video.part')
  const output = path.join(dir, id + '.mp4')
  try {
    await request(url, VIDEO_LIMIT, chunks => fs.writeFile(part, chunks), context)
    await validateMp4(part)
    await fs.writeFile(part + '.title', title)
    await publish(part, output)
    try {
      await publish(part + '.title', output + '.title')
    } catch (error) {
      await fs.unlink(output)
      throw error
    }
    return title
  } finally {
    await fs.rm(temp, { recursive: true, force: true, maxRetries: 3 })
  }
}

module.exports = stage
if (require.main === module || module.id === '[stdin]') {
  stage(...process.argv.slice(2, 5)).catch(error => {
    const messages = {
      EEXIST: '临时区已有同编号文件，请先查看临时区',
      ENOSPC: '临时目录磁盘空间不足',
      EACCES: '临时目录无写入权限'
    }
    console.error(error instanceof ExtractionError ? error.message : messages[error.code] || '视频暂存失败')
    process.exitCode = 1
  })
}
