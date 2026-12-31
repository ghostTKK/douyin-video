// WebView2 invokes this expression with one JSON object. Keep video IDs as strings.
(function scan({ mode, owner, id, trusted, nick, card }) {
  const descriptions = '[data-e2e="video-desc"],[data-e2e="user-post-item-desc"],[data-e2e="video-detail-desc"]';
  const excluded = [
    'aside', 'nav', '[data-e2e*="recommend"]', '[data-e2e*="related"]',
    '[data-e2e*="favorite"]', '[data-e2e*="like-list"]', '[data-e2e*="collection"]',
    '[data-e2e*="comment"]', '[data-e2e*="search-result"]'
  ].join(',');
  const userLink = 'a[href*="/user/"]';
  const videoId = /^\d{15,22}$/;
  const normalize = value => (value || '').replace(/\s+/g, ' ').trim();
  const comparable = value => normalize(value).replace(/\s/g, '').replace(/^[＠@]/, '');
  const visible = element => element.getClientRects().length > 0;
  const find = (root, selector) => Array.from(root.querySelectorAll(selector))
    .filter(element => visible(element) && !element.closest(excluded));

  function douyinUrl(href) {
    if (!href) return null;
    try {
      const url = new URL(href, location.href);
      if (url.protocol !== 'https:' || url.username || url.password || url.port) return null;
      return /^(?:www\.|m\.)?douyin\.com$/.test(url.hostname) ? url : null;
    } catch {
      return null;
    }
  }

  function authorId(element) {
    return douyinUrl(element?.href)?.pathname.match(/^\/user\/([\w-]+)\/?$/)?.[1];
  }

  function authors(root) {
    // A mention inside the description does not identify the author.
    return find(root, userLink).filter(a => !a.closest(descriptions)).map(authorId).filter(Boolean);
  }

  function text(element) {
    if (!element) return '';
    const copy = element.cloneNode(true);
    copy.querySelectorAll('button,script,style,[aria-hidden="true"]').forEach(node => node.remove());
    copy.querySelectorAll('br').forEach(node => node.replaceWith(' '));
    copy.querySelectorAll('img[alt]').forEach(node => node.replaceWith(node.alt));
    return (copy.textContent || '').replace(/[\r\n\t]+/g, ' ').trim();
  }

  function readCaption() {
    if (!videoId.test(id) || current.pathname.replace(/\/$/, '') !== '/video/' + id) {
      return { reason: '已离开当前作品' };
    }
    const active = find(document, '[data-e2e="feed-active-video"]');
    const details = find(document, '[data-e2e="video-detail"],[data-e2e="video-detail-container"]');
    const main = find(document, 'main,[role="main"]');
    if (active.length > 1) return { reason: '多个播放窗口' };
    if (!active.length && (details.length > 1 || (!details.length && main.length > 1))) {
      return { reason: '多个详情窗口' };
    }
    const root = active[0] || details[0] || main[0] || document;
    const badges = find(root, '[data-e2e="video-author"],[data-e2e="video-author-name"],[data-e2e="feed-author"]');
    const ids = badges.flatMap(badge => [
      authorId(badge), authorId(badge.closest(userLink)), ...authors(badge)
    ]).filter(Boolean);
    if (ids.some(value => value !== owner)) {
      return { reason: ids.includes(owner) ? '多个作者待确认' : '作者不符' };
    }

    const complete = value => value && comparable(value) !== comparable(nick)
      && !/^(抖音|抖音安全验证|视频|播放视频)$/.test(value) && !/(…|\.{3}|展开)$/.test(value);
    const titles = find(root, descriptions + ',[data-e2e="feed-video-desc"],[data-e2e="video-title"],h1')
      .filter(element => !element.querySelector('[aria-expanded="false"]'))
      .map(text).filter(complete);
    const original = (card || '').trim();
    const match = titles.find(value => comparable(value) === comparable(original));
    let title = match;
    if (!title && titles.length) {
      const longest = titles.sort((a, b) => b.length - a.length)[0];
      if (!titles.every(value => comparable(longest).includes(comparable(value)))) {
        return { reason: '多个标题待确认' };
      }
      title = longest;
    }
    if (!title && complete(original)) title = original;
    if (!title) return { reason: '未读到完整标题' };

    // Some detail pages omit the profile link. Accept fallback evidence only
    // for a card from the verified profile's own post list.
    if (!ids.length) {
      const names = badges.map(badge => comparable(badge.innerText)).filter(Boolean);
      if (names.length && nick && names.some(name => name !== comparable(nick))) {
        return { reason: '作者不符' };
      }
      const sameName = nick && names.includes(comparable(nick));
      if (trusted !== true || !(match || sameName)) return { reason: '缺少作者信息' };
    }
    return { title };
  }

  function advance(container) {
    while (container && !(container.scrollHeight > container.clientHeight + 50 &&
        /scroll|auto/.test(getComputedStyle(container).overflowY))) {
      container = container.parentElement;
    }
    container = container || document.scrollingElement;
    if (container) container.scrollTop += Math.max(400, container.clientHeight * 0.86);
  }

  function readProfile() {
    if (authorId(location) !== owner) return { name: '', rows: [], reason: '请返回当前账号主页' };
    // The profile tab bar itself may sit in a <nav> excluded from post searches.
    const tabs = Array.from(document.querySelectorAll(
      '[role="tab"][aria-selected="true"],[data-e2e="user-tabbar"] [aria-selected="true"]'
    )).filter(visible);
    if (tabs.some(tab => /喜欢|收藏|推荐|私密|转发/.test(tab.innerText))) {
      return { name: '', rows: [], reason: '请切换到作品页签' };
    }
    const name = normalize(document.querySelector('[data-e2e="user-info"] h1')?.innerText ||
      document.querySelector('h1')?.innerText || document.title.split(/的抖音| - 抖音|的个人主页/)[0]);
    const account = name.replace(/^[＠@]/, '');
    const listSelector = '[data-e2e="user-post-list"],[data-e2e="user-post-item-list"]';
    const itemSelector = '[data-e2e="user-post-item"]';
    const lists = find(document, listSelector);
    const containers = lists.length ? lists : find(document, itemSelector);
    const rows = new Map();
    let last;
    for (const container of containers) {
      const links = container.matches('a[href]') ? [container] : find(container, 'a[href]');
      for (const link of links) {
        const url = douyinUrl(link.href);
        if (!url) continue;
        const video = url.pathname.match(/^\/video\/(\d{15,22})\/?$/)?.[1] ||
          (authorId(link) === owner && url.searchParams.get('modal_id'));
        if (!videoId.test(video) || rows.get(video)?.raw) continue;
        const item = link.closest(itemSelector + ',li') || link;
        if (authors(item).some(value => value !== owner)) continue;
        const label = item.innerText || '';
        if (/^(广告|推荐|转发了)/.test(normalize(label))) continue;
        let raw = text(item.querySelector(descriptions)) || link.title || link.querySelector('img[alt]')?.alt || '';
        if (account && raw.startsWith(account) && /^[：:]/.test(raw.slice(account.length))) {
          raw = raw.slice(account.length + 1).trim();
        }
        if (/^(抖音|视频|播放视频)$/.test(raw)) raw = '';
        const title = raw || label.split('\n').map(normalize)
          .filter(line => line && !/^(置顶|已看过|[\d.:]+[万亿w]?)$/.test(line))
          .sort((a, b) => b.length - a.length)[0] || '';
        const date = item.querySelector('time')?.dateTime ||
          label.match(/20\d\d[-/.]\d{1,2}[-/.]\d{1,2}(?: \d\d:\d\d)?/)?.[0] || '';
        const fromProfile = Boolean(lists.length && link.closest(listSelector) && account);
        rows.set(video, { id: video, title, date, raw, trusted: fromProfile });
        last = item;
      }
    }
    if (containers.length) advance(last?.parentElement || containers[0]);
    return { name, rows: Array.from(rows.values()) };
  }

  const current = douyinUrl(location.href);
  if (!current || current.searchParams.has('modal_id') || !owner || !/^[\w-]+$/.test(owner)) {
    const reason = '请确认账号并关闭弹出的作品';
    return mode === 'scroll' ? { name: '', rows: [], reason } : { reason };
  }
  if (mode === 'scroll') return readProfile();
  if (mode === 'caption') return readCaption();
  return { reason: '未知扫描模式' };
})
