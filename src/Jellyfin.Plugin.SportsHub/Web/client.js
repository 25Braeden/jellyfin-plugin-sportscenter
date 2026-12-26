/* Sports Hub: the sports design inside Jellyfin's web app and the official phone apps.
   Loaded by a script tag that WebClientFilter.cs adds to the start page. Games come from /SportsHub/Home,
   which lists only what the signed-in user may watch. */
(function () {
  'use strict';
  if (window.__sportsHub) { return; }
  window.__sportsHub = true;

  var ALL = 'All';
  var REFRESH_MS = 60000;
  var state = { user: null, data: null, json: '', loaded: 0, loading: false, league: ALL, folders: false };

  var CSS = [
    '.shub{--ink:#0A0E15;--card:#141A24;--line:#1C2330;--text:#E8ECF3;--muted:#9AA4B5;color:var(--text);font-size:15px;line-height:1.4;text-align:left}',
    '.shub[hidden]{display:none!important}',
    // Jellyfin lays out every emby-itemscontainer as a wrapping flex box.
    '.shub.itemsContainer{display:block;width:auto;max-width:100%;min-width:0;overflow:hidden;contain:inline-size}',
    '.shub *{box-sizing:border-box}',
    '.shub a{color:inherit;text-decoration:none}',
    '.shub-display{font-family:"Barlow Condensed","Arial Narrow","Roboto Condensed",system-ui,sans-serif;font-weight:800;letter-spacing:.3px}',
    '.shub-library{background:var(--ink);min-height:100vh;padding-bottom:96px}',
    '.shub-on>:not(.shub){display:none!important}',
    '.shub-hero{position:relative;overflow:hidden;min-height:440px;display:flex;align-items:flex-end}',
    '.shub-logos{position:absolute;inset:0;z-index:1;display:flex;align-items:center;justify-content:flex-end;gap:5vw;padding-right:7vw}',
    '.shub-disc{border-radius:50%;background:#fff;display:grid;place-items:center;flex:none;width:66px;height:66px}',
    '.shub-disc img{width:74%;height:74%;object-fit:contain}',
    '.shub-logos .shub-disc{width:min(200px,18vw);height:min(200px,18vw);box-shadow:0 20px 60px rgba(0,0,0,.35)}',
    '.shub-shade{position:absolute;inset:0;background:linear-gradient(90deg,rgba(10,14,21,.96) 0%,rgba(10,14,21,.75) 40%,rgba(10,14,21,0) 72%),linear-gradient(0deg,#0A0E15 0%,rgba(10,14,21,0) 35%)}',
    '.shub-info{position:relative;z-index:2;padding:40px 3.3% 48px;max-width:min(680px,52vw);display:flex;flex-direction:column;gap:14px}',
    '.shub-kicker{font-weight:700;font-size:13px;letter-spacing:1.5px;color:#B4BDCB;text-transform:uppercase}',
    '.shub h1{margin:0;font-size:clamp(40px,6vw,80px);line-height:.95;text-transform:uppercase}',
    '.shub h1 small{font-size:.45em;color:#B4BDCB;vertical-align:middle}',
    '.shub-meta{display:flex;flex-wrap:wrap;align-items:center;gap:12px;color:#C9D1DD}',
    '.shub-tag{font-weight:700;font-size:12px;letter-spacing:.5px;padding:4px 8px;border-radius:4px;background:#fff;color:#0A0E15}',
    '.shub-tag.shub-live{background:#D93A40;color:#fff;letter-spacing:1px;box-shadow:0 0 0 1.5px rgba(255,255,255,.85)}',
    '.shub-score{font-size:26px;color:#fff}',
    '.shub a.shub-watch{display:inline-flex;align-items:center;border-radius:10px;padding:0 26px;min-height:52px;font-weight:700;font-size:17px;background:#fff;color:#0A0E15}',
    '.shub-chips{display:flex;flex-wrap:wrap;gap:10px;padding:12px 3.3% 24px}',
    '.shub button{border:0;margin:0;font-family:inherit;font-weight:600;font-size:14px;line-height:1.2;padding:10px 18px;border-radius:999px;cursor:pointer;min-height:44px;background:#1C2330;color:var(--text)}',
    '.shub button[aria-pressed=true]{background:#fff;color:#0A0E15}',
    '.shub-section{margin:0 0 30px}',
    '.shub-library .shub-section h2{margin:0 0 12px;padding:0 3.3%;font-size:22px;font-weight:600}',
    '.shub h2 span{font-weight:500;font-size:15px;color:var(--muted);margin-left:8px}',
    '.shub-row{display:flex;gap:16px;overflow-x:auto;padding:4px 3.3% 12px;scroll-padding:0 3.3%;scrollbar-width:thin;scrollbar-color:#3A4558 transparent}',
    '.shub-item{--thumb:169px;flex:0 0 300px;min-width:0;position:relative}',
    '.shub a.shub-card{display:block;border-radius:12px;overflow:hidden;background:var(--card);outline:2px solid transparent;transition:outline-color .15s,transform .15s}',
    '.shub a.shub-card:hover,.shub a.shub-card:focus-visible{outline-color:#fff;transform:translateY(-2px)}',
    '.shub a.shub-watch:focus-visible,.shub button:focus-visible{outline:3px solid #7FB4FF;outline-offset:2px}',
    '.shub-thumb{position:relative;height:var(--thumb);display:flex;align-items:center;justify-content:center;gap:34px}',
    '.shub-thumb .shub-tag{position:absolute;top:10px;left:10px}',
    // Sits inside the picture's bottom edge, below the logos. ::after keeps the touch area 44px tall.
    '.shub button.shub-pick{position:absolute;left:10px;top:calc(var(--thumb) - 38px);height:30px;min-height:0;padding:0 12px;background:rgba(10,14,21,.8);color:#fff;font-size:13px}',
    '.shub button.shub-pick::after{content:"";position:absolute;inset:-7px 0}',
    '.shub button.shub-second{min-height:52px;border-radius:10px;padding:0 22px;font-size:17px;margin-left:12px;background:rgba(10,14,21,.6);color:#fff}',
    '.shub-sources{border:0;border-radius:16px;padding:20px;width:min(460px,92vw);max-height:80vh;overflow:auto;background:var(--card);color:var(--text)}',
    '.shub-sources::backdrop{background:rgba(0,0,0,.6)}',
    '.shub-sources h3{margin:0 0 12px;font-size:20px}',
    '.shub a.shub-source{display:block;padding:12px 14px;border-radius:10px;background:var(--line);margin-bottom:8px;overflow-wrap:anywhere}',
    '.shub a.shub-source:hover,.shub a.shub-source:focus-visible{outline:2px solid #fff}',
    '.shub-source strong,.shub-source span{display:block}',
    '.shub-source span{color:var(--muted);font-size:13px}',
    '.shub-ch{position:absolute;top:10px;right:10px;background:rgba(10,14,21,.8);color:#fff;font-size:12px;font-weight:600;padding:4px 8px;border-radius:4px;max-width:60%;white-space:nowrap;overflow:hidden;text-overflow:ellipsis}',
    '.shub-body{padding:12px 14px 14px;display:flex;flex-direction:column;gap:4px}',
    '.shub-line1{display:flex;justify-content:space-between;gap:8px;font-weight:600}',
    '.shub-line1 span:first-child{overflow:hidden;text-overflow:ellipsis;white-space:nowrap}',
    '.shub-line1 .shub-display{font-size:18px;flex:none}',
    '.shub-line2{font-size:13px;color:var(--muted);white-space:nowrap;overflow:hidden;text-overflow:ellipsis}',
    '.shub-empty{color:var(--muted);padding:40px 3.3%;margin:0}',
    '.shub-foot{padding:0 3.3%}',
    '.shub-home{margin:0 0 8px}',
    '.shub-home h2{color:rgba(255,255,255,.7)}',
    '.shub-home .shub-more{color:var(--muted);font-size:15px;margin-left:12px;padding:10px 0}',
    '@media (max-width:900px){',
    '.shub-hero{flex-direction:column;align-items:stretch;min-height:0}',
    '.shub-logos{position:relative;inset:auto;justify-content:center;padding:28px 0 0;gap:10vw}',
    '.shub-logos .shub-disc{width:112px;height:112px}',
    '.shub-shade{background:linear-gradient(0deg,#0A0E15 0%,rgba(10,14,21,.88) 52%,rgba(10,14,21,0) 100%)}',
    '.shub-info{max-width:none;padding:24px 16px 28px}',
    '.shub-library .shub-section h2,.shub-empty,.shub-foot{padding-left:16px;padding-right:16px}',
    '.shub-row{padding-left:16px;padding-right:16px;gap:12px}',
    '.shub-home .shub-row{padding-left:3.3%;padding-right:3.3%}',
    '.shub-item{--thumb:153px;flex-basis:min(272px,78vw)}',
    '.shub-chips{flex-wrap:nowrap;overflow-x:auto;padding:12px 16px 20px;scrollbar-width:none}',
    '.shub-chips button{flex:none}',
    '}',
    '@media (prefers-reduced-motion:reduce){.shub a.shub-card{transition:none}}'
  ].join('\n');

  function el(tag, cls, text) {
    var n = document.createElement(tag);
    if (cls) { n.className = cls; }
    if (text !== undefined && text !== null) { n.textContent = text; }
    return n;
  }

  function color(hex, fallback) { return /^[0-9a-fA-F]{6}$/.test(hex || '') ? '#' + hex : fallback; }
  function split(g) { return 'linear-gradient(115deg,' + color(g.Away.Color, '#333') + ' 0 50%,' + color(g.Home.Color, '#555') + ' 50% 100%)'; }
  function name(t) { return (t.Rank ? '#' + t.Rank + ' ' : '') + t.Short; }
  function time(iso) { return new Date(iso).toLocaleTimeString([], { hour: 'numeric', minute: '2-digit' }); }
  function isLive(g) { return g.State === 'Live'; }

  function logo(team) {
    var disc = el('span', 'shub-disc');
    if (/^https:\/\//.test(team.Logo || '')) {
      var img = el('img');
      img.alt = '';
      img.referrerPolicy = 'no-referrer';
      img.src = team.Logo;
      disc.appendChild(img);
    } else {
      var t = el('span', 'shub-display', team.Abbreviation);
      t.style.color = color(team.Color, '#333');
      disc.appendChild(t);
    }
    return disc;
  }

  // A live game plays in Jellyfin's own player: its card click handler (emby-itemscontainer) acts on these
  // attributes. Without it, and for games that haven't started, the link opens the channel's page.
  // The game's own item plays the best channel that works; a source plays that channel.
  function link(g, cls, source) {
    var id = source ? source.ChannelId : (g.GameItemId || g.ChannelId);
    var a = el('a', cls);
    a.href = '#/details?id=' + encodeURIComponent(id) + '&serverId=' + encodeURIComponent(window.ApiClient.serverId());
    if (isLive(g)) {
      a.classList.add('itemAction');
      a.setAttribute('data-action', 'play');
      a.setAttribute('data-id', id);
      a.setAttribute('data-serverid', window.ApiClient.serverId());
      a.setAttribute('data-type', source || !g.GameItemId ? 'TvChannel' : 'Video');
      a.setAttribute('data-mediatype', 'Video');
      a.setAttribute('data-isfolder', 'false');
    }
    return a;
  }

  function hasSources(g) { return isLive(g) && g.Sources && g.Sources.length > 1; }

  // Lists the channels that show a game. It is inside the sports view, so the same click handling plays them.
  function pickSource(g, from) {
    var root = from.closest('.shub');
    var d = el('dialog', 'shub-sources');
    d.setAttribute('aria-label', 'Sources for ' + name(g.Away) + ' at ' + name(g.Home));
    d.appendChild(el('h3', null, name(g.Away) + ' at ' + name(g.Home)));
    var best = link(g, 'shub-source');
    best.appendChild(el('strong', null, 'Best available'));
    best.appendChild(el('span', null, 'Picks the best channel, and skips ones that don’t start'));
    if (g.GameItemId) { d.appendChild(best); }
    g.Sources.forEach(function (s) {
      var a = link(g, 'shub-source', s);
      a.appendChild(el('strong', null, s.Name));
      a.appendChild(el('span', null, s.Quality || 'Not tested yet'));
      d.appendChild(a);
    });
    d.appendChild(button('Close', function () { d.close(); }));
    d.addEventListener('click', function (e) { if (e.target === d || e.target.closest('a')) { setTimeout(function () { d.close(); }, 0); } });
    d.addEventListener('close', function () {
      if (d.parentNode) { d.parentNode.removeChild(d); }
      draw();
    });
    root.appendChild(d);
    d.showModal();
  }

  function sourcesButton(g, text) {
    var b = button(text, function () { pickSource(g, b); });
    b.setAttribute('aria-label', 'Choose a source for ' + name(g.Away) + ' at ' + name(g.Home));
    b.setAttribute('aria-haspopup', 'dialog');
    return b;
  }

  function card(g) {
    var live = isLive(g);
    var a = link(g, 'shub-card');
    a.setAttribute('aria-label', name(g.Away) + ' at ' + name(g.Home) + ', ' + (live ? 'live, ' + g.Status : 'starts ' + time(g.Start)) + ', on ' + g.ChannelName);
    var thumb = el('div', 'shub-thumb');
    thumb.style.background = split(g);
    thumb.appendChild(logo(g.Away));
    thumb.appendChild(logo(g.Home));
    thumb.appendChild(el('span', 'shub-tag' + (live ? ' shub-live' : ''), live ? 'LIVE' : time(g.Start)));
    thumb.appendChild(el('span', 'shub-ch', g.LeagueChannel || g.ChannelName));
    a.appendChild(thumb);
    var body = el('div', 'shub-body');
    var l1 = el('div', 'shub-line1');
    l1.appendChild(el('span', null, name(g.Away) + ' at ' + name(g.Home)));
    if (live) { l1.appendChild(el('span', 'shub-display', (g.Away.Score || '0') + '–' + (g.Home.Score || '0'))); }
    body.appendChild(l1);
    body.appendChild(el('div', 'shub-line2', [g.League, live ? g.Status : (g.Note || g.Venue), g.ChannelName].filter(Boolean).join(' · ')));
    a.appendChild(body);
    var item = el('div', 'shub-item');
    item.appendChild(a);
    if (hasSources(g)) {
      var b = sourcesButton(g, 'Sources');
      b.className = 'shub-pick';
      item.appendChild(b);
    }
    return item;
  }

  function row(key, games) {
    var r = el('div', 'shub-row');
    r.setAttribute('data-row', key);
    games.forEach(function (g) { r.appendChild(card(g)); });
    return r;
  }

  function section(title, sub, games) {
    var s = el('section', 'shub-section');
    var h2 = el('h2', null, title);
    h2.appendChild(el('span', null, sub));
    s.appendChild(h2);
    s.appendChild(row(title + sub, games));
    return s;
  }

  function hero(g) {
    var live = isLive(g);
    var h = el('section', 'shub-hero');
    h.setAttribute('aria-label', 'Featured game');
    h.style.background = split(g);
    var logos = el('div', 'shub-logos');
    logos.setAttribute('aria-hidden', 'true');
    logos.appendChild(logo(g.Away));
    logos.appendChild(logo(g.Home));
    h.appendChild(logos);
    h.appendChild(el('div', 'shub-shade'));
    var info = el('div', 'shub-info');
    info.appendChild(el('div', 'shub-kicker', g.League + ' · ' + (g.Favorite ? 'Your team' : (g.Note || 'Featured game'))));
    var h1 = el('h1', 'shub-display');
    h1.appendChild(document.createTextNode(name(g.Away) + ' '));
    h1.appendChild(el('small', null, 'at'));
    h1.appendChild(el('br'));
    h1.appendChild(document.createTextNode(name(g.Home)));
    info.appendChild(h1);
    var meta = el('div', 'shub-meta');
    meta.appendChild(el('span', 'shub-tag' + (live ? ' shub-live' : ''), live ? 'LIVE' : time(g.Start)));
    if (live) {
      meta.appendChild(el('span', 'shub-score shub-display', g.Away.Abbreviation + ' ' + (g.Away.Score || '0') + ' – ' + (g.Home.Score || '0') + ' ' + g.Home.Abbreviation));
      meta.appendChild(el('span', null, g.Status));
    }
    meta.appendChild(el('span', null, 'on ' + g.ChannelName));
    info.appendChild(meta);
    var watch = link(g, 'shub-watch');
    watch.textContent = live ? 'Watch live' : 'Go to channel';
    var wrap = el('div');
    wrap.appendChild(watch);
    if (hasSources(g)) {
      var pick = sourcesButton(g, 'Choose source');
      pick.className = 'shub-watch shub-second';
      wrap.appendChild(pick);
    }
    info.appendChild(wrap);
    h.appendChild(info);
    return h;
  }

  function button(text, onClick) {
    var b = el('button', null, text);
    b.type = 'button';
    b.addEventListener('click', onClick);
    return b;
  }

  function fillLibrary(root) {
    var d = state.data;
    if (!d) {
      root.appendChild(el('p', 'shub-empty', state.failed ? 'Could not load games. Trying again in a minute.' : 'Loading games…'));
      root.appendChild(foot());
      return;
    }
    var live = d.Live.reduce(function (all, r) { return all.concat(r.Games); }, []);
    var leagues = live.concat(d.StartingSoon).map(function (g) { return g.League; });
    if (state.league !== ALL && leagues.indexOf(state.league) < 0) { state.league = ALL; }
    var pick = function (g) { return state.league === ALL || g.League === state.league; };
    var soon = d.StartingSoon.filter(pick);
    var top = state.league === ALL ? d.Featured : live.filter(pick)[0] || soon[0];
    if (top) { root.appendChild(hero(top)); }

    var chips = el('div', 'shub-chips');
    chips.setAttribute('role', 'group');
    chips.setAttribute('aria-label', 'Filter by league');
    [ALL, 'NBA', 'NFL', 'College Football', 'College Basketball'].forEach(function (l) {
      if (l !== ALL && leagues.indexOf(l) < 0) { return; }
      var b = button(l, function () { state.league = l; draw(); });
      b.setAttribute('aria-pressed', String(state.league === l));
      chips.appendChild(b);
    });
    if (top) { root.appendChild(chips); }

    d.Live.forEach(function (r) {
      if (state.league === ALL || r.League === state.league) { root.appendChild(section('On now', r.League, r.Games)); }
    });
    if (soon.length) { root.appendChild(section('Starting soon', 'Next 12 hours', soon)); }
    if (!top) { root.appendChild(el('p', 'shub-empty', 'No games on your channels right now.')); }
    root.appendChild(foot());
  }

  function foot() {
    var f = el('div', 'shub-foot');
    f.appendChild(button('Browse as folders', function () { state.folders = true; tick(); }));
    return f;
  }

  function fillHome(root) {
    var d = state.data;
    var live = d ? d.Live.reduce(function (all, r) { return all.concat(r.Games); }, []) : [];
    var games = live.length ? live.sort(function (a, b) { return b.Airings - a.Airings; }) : (d ? d.StartingSoon : []);
    root.hidden = !games.length;
    if (!games.length) { return; }
    var head = el('div', 'sectionTitleContainer sectionTitleContainer-cards padded-left');
    head.appendChild(el('h2', 'sectionTitle sectionTitle-cards', live.length ? 'On now in sports' : 'Starting soon in sports'));
    if (d.LibraryId) {
      var more = el('a', 'shub-more', 'See all');
      more.href = libraryHash(d.LibraryId);
      head.appendChild(more);
    }
    root.appendChild(head);
    root.appendChild(row('home', games));
  }

  function libraryHash(id) { return '#/list?parentId=' + encodeURIComponent(id) + '&serverId=' + encodeURIComponent(window.ApiClient.serverId()); }

  // Draws a view again in place, keeping the rows' scroll positions and the focused link.
  function fill(root) {
    var scroll = {};
    root.querySelectorAll('.shub-row').forEach(function (r) { scroll[r.getAttribute('data-row')] = r.scrollLeft; });
    var focusable = Array.prototype.slice.call(root.querySelectorAll('a,button'));
    var focused = focusable.indexOf(document.activeElement);
    root.textContent = '';
    (root.classList.contains('shub-home') ? fillHome : fillLibrary)(root);
    root.querySelectorAll('.shub-row').forEach(function (r) { r.scrollLeft = scroll[r.getAttribute('data-row')] || 0; });
    if (focused >= 0) {
      var next = root.querySelectorAll('a,button')[focused];
      if (next) { next.focus({ preventScroll: true }); }
    }
  }

  function draw() {
    // An open list of sources is drawn over when it closes.
    if (document.querySelector('.shub dialog[open]')) { return; }
    document.querySelectorAll('.shub').forEach(fill);
  }

  function make(cls) {
    // "is" gives the view Jellyfin's card click handling; the page's custom-element support upgrades it.
    var holder = el('div');
    holder.innerHTML = '<div is="emby-itemscontainer" data-contextmenu="false" data-multiselect="false"></div>';
    var root = holder.firstChild;
    root.className = 'shub ' + cls;
    return root;
  }

  function load() {
    var api = window.ApiClient;
    if (state.loading || Date.now() - state.loaded < REFRESH_MS - 1000) { return; }
    var user = api.getCurrentUserId();
    state.loading = true;
    api.getJSON(api.getUrl('SportsHub/Home')).then(function (d) {
      state.loading = false;
      if (user !== state.user) { return; }
      state.loaded = Date.now();
      var json = JSON.stringify([d.Featured, d.Live, d.StartingSoon, d.LibraryId]);
      var changed = json !== state.json || state.failed;
      state.failed = false;
      state.data = d;
      state.json = json;
      if (changed) { tick(); draw(); }
    }, function () {
      state.loading = false;
      state.loaded = Date.now();
      state.failed = true;
      if (!state.data) { draw(); }
    });
  }

  function query() {
    var h = window.location.hash;
    var q = h.indexOf('?');
    return { path: (q < 0 ? h : h.slice(0, q)).replace(/^#!?\/?/, '').replace(/\.html$/, ''), params: new URLSearchParams(q < 0 ? '' : h.slice(q + 1)) };
  }

  function hasLive() { return !!state.data && state.data.Live.some(function (r) { return r.Games.length; }); }

  // The row goes under My Media while a game is live, and otherwise under Continue Watching, if there is any.
  // Home's rows load one by one, so this runs again as they appear, and when games start and end.
  function placeHome(home) {
    var after = home.querySelector(':scope > .section0');
    if (!hasLive()) {
      // Next Up reloads on the same events, but its title links to a page of its own.
      var resume = Array.prototype.filter.call(home.querySelectorAll(':scope > .verticalSection:not(.hide):not(.shub)'), function (s) {
        return s.querySelector('.itemsContainer[data-monitor^="videoplayback"] > .card') && !s.querySelector('.sectionTitleContainer a');
      })[0];
      if (resume && !(after && resume.compareDocumentPosition(after) & Node.DOCUMENT_POSITION_FOLLOWING)) { after = resume; }
    }
    var root = home.querySelector(':scope > .shub');
    var next = after ? after.nextSibling : home.firstChild;
    if (!root) {
      root = make('shub-home verticalSection');
      home.insertBefore(root, next);
      fill(root);
    } else if (next !== root && !root.contains(document.activeElement)) {
      // Moving an element resets how far its row was scrolled.
      var row = root.querySelector('.shub-row');
      var left = row ? row.scrollLeft : 0;
      home.insertBefore(root, next);
      if (row) { row.scrollLeft = left; }
    }
  }

  // Makes the page match where the app is now. Safe to run at any time, as often as needed.
  function tick() {
    var api = window.ApiClient;
    var user = api && api.getCurrentUserId && api.getCurrentUserId();
    if (user !== state.user) {
      state.user = user;
      state.data = null;
      state.json = '';
      state.loaded = 0;
      state.failed = false;
      state.league = ALL;
      document.querySelectorAll('.shub').forEach(remove);
    }
    if (!user) { return; }

    var at = query();
    var home = null;
    var library = null;
    if (at.path === 'home' || at.path === '') {
      home = document.querySelector('#indexPage:not(.hide) #homeTab .homeSectionsContainer');
    } else if (at.path === 'list' && state.data && state.data.LibraryId && at.params.get('parentId') === state.data.LibraryId) {
      var tools = document.querySelector('.libraryPage:not(.hide) > div > .itemsViewSettingsContainer');
      library = tools && tools.closest('.libraryPage');
    }
    if (at.path !== 'list') { state.folders = false; }

    document.querySelectorAll('.shub').forEach(function (v) {
      if (v.parentNode !== home && v.parentNode !== library) { remove(v); }
    });

    if (home) { placeHome(home); }
    if (library) {
      if (!library.querySelector(':scope > .shub')) {
        var l = make('shub-library');
        library.insertBefore(l, library.firstChild);
        fill(l);
      }
      library.classList.toggle('shub-on', !state.folders);
      library.querySelector(':scope > .shub').style.display = state.folders ? 'none' : '';
    }
    if (home || library || (at.path === 'list' && !state.data)) { load(); }
  }

  function remove(view) {
    if (view.parentNode) {
      view.parentNode.classList.remove('shub-on');
      view.parentNode.removeChild(view);
    }
  }

  var style = el('style', null, CSS);
  document.head.appendChild(style);

  var queued = false;
  function soon() {
    if (queued) { return; }
    queued = true;
    setTimeout(function () { queued = false; tick(); }, 60);
  }
  document.addEventListener('viewshow', soon);
  window.addEventListener('hashchange', soon);
  window.addEventListener('popstate', soon);
  new MutationObserver(soon).observe(document.documentElement, { childList: true, subtree: true, attributes: true, attributeFilter: ['class'] });
  setInterval(function () { if (!document.hidden && document.querySelector('.shub')) { load(); } }, REFRESH_MS);
  document.addEventListener('visibilitychange', function () { if (!document.hidden) { soon(); } });
  soon();
})();
