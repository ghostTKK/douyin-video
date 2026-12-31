const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');

const source = fs.readFileSync(path.join(__dirname, '../../src/Douyin.Desktop/Scripts/scan.js'), 'utf8');
const owner = 'account-1';
const id = '7450000000000000001';
const second = '7450000000000000002';
const profile = 'https://www.douyin.com/user/' + owner;
const video = 'https://www.douyin.com/video/' + id;
const nick = '示例作者';
const card = '标题 "ID" MODE OWNER\n#话题';

function invoke(document, href, options) {
  // Match the desktop host's JSON invocation and WebView2 result serialization.
  const args = JSON.stringify({ owner, id, nick, card, trusted: true, ...options });
  const context = { URL, location: new URL(href), document, getComputedStyle: () => ({ overflowY: 'auto' }) };
  const result = vm.runInNewContext('(' + source + ')(' + args + ')', context);
  return JSON.parse(JSON.stringify(result));
}

function element(props = {}) {
  return {
    innerText: '', getClientRects: () => [1], closest: () => null,
    matches: () => false, querySelectorAll: () => [], querySelector: () => null,
    cloneNode() { return element({ textContent: this.innerText }); },
    ...props
  };
}

function post(href, { author = owner, hidden, excluded, description, date, label = '' } = {}) {
  const item = element({
    innerText: label,
    querySelector(selector) {
      if (selector === 'time' && date) return { dateTime: date };
      if (selector.includes('video-desc') && description) return element({ innerText: description });
      return null;
    },
    querySelectorAll: () => [element({ href: '/user/' + author })]
  });
  return element({
    href, matches: selector => selector === 'a[href]',
    getClientRects: () => hidden ? [] : [1],
    closest(selector) {
      if (selector.includes('recommend') && excluded) return item;
      if (selector.includes('user-post-item') || selector.includes('user-post-list')) return item;
      return null;
    }
  });
}

function home(links, { tab = '作品', fallback = false } = {}) {
  const list = element({ querySelectorAll: () => links });
  return element({
    title: nick + '的抖音', scrollingElement: { scrollTop: 0, clientHeight: 600 },
    querySelectorAll(selector) {
      if (selector.includes('aria-selected')) return [element({
        innerText: tab, closest: query => query.includes('nav') ? {} : null
      })];
      if (selector.includes('user-post-list')) return fallback ? [] : [list];
      if (selector.includes('user-post-item')) return links;
      // Unrelated page-level links must never be scraped.
      return [post('/video/7550000000000000123')];
    }
  });
}

test('scroll reads exact profile and modal IDs, preserves Unicode, deduplicates and scrolls', () => {
  const doc = home([
    post(video, { description: nick + '：标题 🌟', date: '2026-12-01' }),
    post(video, { description: '重复' }),
    post('/user/' + owner + '?modal_id=' + second, { label: '置顶\n2.6万\n第二个标题' })
  ]);
  assert.deepEqual(invoke(doc, profile, { mode: 'scroll' }), {
    name: nick, rows: [
      { id, raw: '标题 🌟', title: '标题 🌟', date: '2026-12-01', trusted: true },
      { id: second, raw: '', title: '第二个标题', date: '', trusted: true }
    ]
  });
  assert.ok(doc.scrollingElement.scrollTop > 0);
});

test('scroll ignores malformed, unsupported, unrelated, hidden, promoted and foreign posts', () => {
  const doc = home([
    post('https://[broken'), post('https://douyin.com.example/video/' + id),
    post('http://www.douyin.com/video/' + id), post('/note/' + id), post('/video/123'),
    post('/user/other?modal_id=' + id), post(video, { hidden: true }), post(video, { excluded: true }),
    post(video, { author: 'other' }), post(video, { label: '广告' }), post(video, { label: '转发了' })
  ]);
  assert.deepEqual(invoke(doc, profile, { mode: 'scroll' }).rows, []);
});

test('only listed posts can provide fallback author evidence', () => {
  const doc = home([post(video)], { fallback: true });
  const result = invoke(doc, profile, { mode: 'scroll' });
  assert.equal(result.rows.length, 1);
  assert.equal(result.rows[0].trusted, false);
});

test('wrong profile, modal, external origin and non-post tabs stop without scrolling', () => {
  for (const [href, tab] of [
    [profile + '-suffix'], [profile + '?modal_id=' + id], ['https://example.org/user/' + owner],
    [profile, '收藏'], [profile, '喜欢'], [profile, '推荐']
  ]) {
    const doc = home([post(video)], { tab });
    const result = invoke(doc, href, { mode: 'scroll' });
    assert.deepEqual(result.rows, []);
    assert.ok(result.reason);
    assert.equal(doc.scrollingElement.scrollTop, 0);
  }
});

function detail({ ids = [owner], titles = [card], badge, count = 1, href = video, options } = {}) {
  const root = element({
    querySelectorAll(selector) {
      if (selector.includes('video-author')) return badge ? [element({ innerText: badge })]
        : ids.map(value => element({ href: '/user/' + value }));
      if (selector.includes('video-desc')) return titles.map(innerText => element({ innerText }));
      if (selector.includes('/user/')) return [element({ href: '/user/unrelated' })];
      return [];
    }
  });
  const doc = element({ querySelectorAll: selector => selector.includes('feed-active') ? Array(count).fill(root) : [] });
  return invoke(doc, href, { mode: 'caption', ...options });
}

test('caption handles symbols and newlines, accepts a confirmed owner and skips unrelated user links', () => {
  assert.equal(detail().title, card.replace('\n', ' '));
  assert.equal(detail({ titles: [], options: { trusted: false } }).title, card);
  assert.equal(detail({ titles: ['短标题', '更长的短标题'] }).title, '更长的短标题');
  assert.equal(detail({ ids: ['other'] }).reason, '作者不符');
  assert.equal(detail({ ids: [owner, 'other'] }).reason, '多个作者待确认');
});

test('caption fallback requires trustworthy matching information and rejects conflicting names', () => {
  assert.ok(detail({ ids: [], titles: [card, card] }).title);
  assert.ok(detail({ badge: '@' + nick, titles: ['完整标题'] }).title);
  assert.equal(detail({ ids: [], options: { trusted: false } }).reason, '缺少作者信息');
  assert.equal(detail({ ids: [], titles: ['另一个作品'] }).reason, '缺少作者信息');
  assert.equal(detail({ badge: '其他作者' }).reason, '作者不符');
});

test('caption rejects ambiguous windows, incomplete titles, navigation and unsupported modes', () => {
  assert.equal(detail({ count: 2 }).reason, '多个播放窗口');
  assert.equal(detail({ titles: ['甲', '乙'] }).reason, '多个标题待确认');
  assert.equal(detail({ titles: ['未展开…'], options: { card: '原文...' } }).reason, '未读到完整标题');
  assert.equal(detail({ href: video + '3' }).reason, '已离开当前作品');
  assert.ok(detail({ href: video + '?modal_id=' + second }).reason);
  assert.ok(detail({ href: 'https://example.org/video/' + id }).reason);
  assert.equal(detail({ options: { mode: 'save' } }).reason, '未知扫描模式');
});
