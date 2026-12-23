(() => {
    'use strict';

    const REPO = 'punisher-303/GHOSTWing';
    const API_LATEST = `https://api.github.com/repos/${REPO}/releases/latest`;
    const RAW_VERSION = `https://raw.githubusercontent.com/${REPO}/main/version.json`;
    const RELEASES_PAGE = `https://github.com/${REPO}/releases/latest`;
    const THEME_KEY = 'gw-theme';
    const DEFAULT_FOOTER = 'Make Your Games Borderless Window Otherwise App may not work. Do not run any app in Full Screen background, including GHOSTWing.';

    const $ = (sel, root = document) => root.querySelector(sel);
    const $$ = (sel, root = document) => [...root.querySelectorAll(sel)];
    const clamp = (v, a, b) => Math.min(b, Math.max(a, v));
    const escapeHtml = (s) => String(s).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;');

    /* ============ THEME ============ */
    const root = document.documentElement;
    const themeBtn = $('#themeToggle');

    function setTheme(theme) {
        root.dataset.theme = theme;
        if (themeBtn) themeBtn.setAttribute('aria-checked', theme === 'dark');
        try { localStorage.setItem(THEME_KEY, theme); } catch (e) { /* private mode */ }
    }

    let startTheme = null;
    try { startTheme = localStorage.getItem(THEME_KEY); } catch (e) { /* ignore */ }
    if (!startTheme) {
        startTheme = window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light';
    }
    setTheme(startTheme === 'dark' ? 'dark' : 'light');

    if (themeBtn) {
        themeBtn.addEventListener('click', () => {
            setTheme(root.dataset.theme === 'dark' ? 'light' : 'dark');
        });
    }

    const yearEl = $('#year');
    if (yearEl) yearEl.textContent = String(new Date().getFullYear());

    /* ============ TOAST ============ */
    const toastEl = $('#toast');
    const toastText = $('#toastText');
    let toastTimer = null;

    function toast(message) {
        if (!toastEl || !toastText) return;
        toastText.textContent = message;
        toastEl.classList.add('show');
        clearTimeout(toastTimer);
        toastTimer = setTimeout(() => toastEl.classList.remove('show'), 2200);
    }

    /* ============ DYNAMIC RELEASE ============ */
    function formatSize(bytes) {
        if (!bytes || bytes <= 0) return '0 KB';
        if (bytes >= 1048576) return (bytes / 1048576).toFixed(1) + ' MB';
        return Math.max(1, Math.round(bytes / 1024)) + ' KB';
    }

    function setDownloadLinks(url) {
        $$('[data-download]').forEach((a) => {
            a.href = url;
            a.target = '_blank';
            a.rel = 'noopener';
        });
    }

    function setVersion(tag) {
        const clean = String(tag || '').replace(/^v/i, '');
        const withV = 'v' + clean;
        $$('[data-version]').forEach((el) => {
            el.textContent = el.dataset.plain !== undefined ? clean : withV;
        });
        const nav = $('#navVersion');
        if (nav) nav.textContent = withV;
        const pill = $('#appVersionPill');
        if (pill) pill.textContent = withV;
        const about = $('#appAboutVersion');
        if (about) about.textContent = clean;
        $$('[data-download-label]').forEach((el) => {
            el.textContent = `Download ${withV}`;
        });
    }

    function mdToHtml(md) {
        const inline = (s) => escapeHtml(s)
            .replace(/\*\*(.+?)\*\*/g, '<strong>$1</strong>')
            .replace(/`(.+?)`/g, '<code>$1</code>');
        const out = [];
        let inList = false;
        const closeList = () => { if (inList) { out.push('</ul>'); inList = false; } };
        for (const raw of String(md || '').split(/\r?\n/)) {
            const line = raw.trim();
            if (!line) { closeList(); continue; }
            if (/^###\s+/.test(line)) {
                closeList();
                out.push(`<h4>${inline(line.replace(/^###\s+/, ''))}</h4>`);
            } else if (/^##\s+/.test(line)) {
                closeList();
                out.push(`<h3>${inline(line.replace(/^##\s+/, ''))}</h3>`);
            } else if (/^[-*]\s+/.test(line)) {
                if (!inList) { out.push('<ul>'); inList = true; }
                out.push(`<li>${inline(line.replace(/^[-*]\s+/, ''))}</li>`);
            } else if (/^---+$/.test(line)) {
                closeList();
            } else {
                closeList();
                out.push(`<p>${inline(line)}</p>`);
            }
        }
        closeList();
        return out.join('\n');
    }

    async function loadRelease() {
        try {
            const res = await fetch(API_LATEST, { headers: { Accept: 'application/vnd.github+json' } });
            if (!res.ok) throw new Error('GitHub API ' + res.status);
            const rel = await res.json();
            const tag = rel.tag_name || 'v1.2.0';
            setVersion(tag);

            const assets = Array.isArray(rel.assets) ? rel.assets : [];
            const asset = assets.find((a) => /\.exe$/i.test(a.name)) || assets[0];
            setDownloadLinks(asset ? asset.browser_download_url : (rel.html_url || RELEASES_PAGE));

            if (asset) {
                const sizeText = `${formatSize(asset.size)} portable exe`;
                $$('[data-size]').forEach((el) => { el.textContent = sizeText; });
            }

            const notes = $('#releaseNotes');
            if (notes) {
                const html = rel.body ? mdToHtml(rel.body).replace(/^\s*<h3>\[[^\]]+\][^<]*<\/h3>\s*/, '') : '';
                notes.innerHTML = html || '<p>No release notes for this version.</p>';
            }

            const meta = $('#releaseMeta');
            if (meta) {
                if (rel.published_at) {
                    const d = new Date(rel.published_at);
                    meta.textContent = 'Released ' + d.toLocaleDateString(undefined, { year: 'numeric', month: 'short', day: 'numeric' });
                } else {
                    meta.textContent = 'Latest release';
                }
            }
        } catch (err) {
            console.warn('Release fetch failed, using fallback:', err);
            setDownloadLinks(RELEASES_PAGE);
            const notes = $('#releaseNotes');
            if (notes) {
                notes.innerHTML = '<p>Could not load the release notes right now. Open GitHub to read them.</p>';
            }
            try {
                const res = await fetch(RAW_VERSION);
                if (res.ok) {
                    const data = await res.json();
                    if (data.version) setVersion('v' + data.version);
                    if (data.footer_text) setFooterText(data.footer_text);
                }
            } catch (e) { /* keep static fallback */ }
        }
    }

    function setFooterText(text) {
        if (!text) return;
        $$('[data-footer-text]').forEach((el) => { el.textContent = text; });
    }

    async function loadVersionJson() {
        try {
            const res = await fetch(RAW_VERSION);
            if (!res.ok) return;
            const data = await res.json();
            if (data.footer_text) setFooterText(data.footer_text);
        } catch (e) { /* keep default footer */ }
    }

    /* ============ APP DEMO STATE ============ */
    const COLORS = {
        green: '#22C55E',
        red: '#EF4444',
        cyan: '#06B6D4',
        white: '#F8FAFC',
        yellow: '#FACC15',
        blue: '#3B82F6',
        magenta: '#D946EF'
    };

    const state = {
        vertical: 1.20,
        horizontal: 0.40,
        delay: 8,
        mode: 'rightLeft',
        engine: false,
        stealth: true,
        ads: false,
        appOpacity: 1,
        crosshair: {
            enabled: true,
            shape: 'cross',
            color: 'red',
            size: 10,
            stroke: 2,
            gap: 3,
            opacity: 100,
            dot: true,
            outline: true,
            hideOnAds: false,
            fov: false,
            fovSize: 160
        },
        calib: {
            enabled: true,
            crouch: 0.80,
            step: 0.05,
            global: 1.00,
            hud: true
        },
        stats: {
            enabled: true,
            color: 'red',
            size: 12,
            x: 6,
            y: 80
        },
        flags: {
            startup: false,
            minTray: true,
            startMin: false,
            pauseMenus: true
        },
        presets: [
            { name: 'M762', vertical: 1.20, horizontal: 0.40, delay: 8 },
            { name: 'AKM', vertical: 1.45, horizontal: 0.55, delay: 7 },
            { name: 'M416', vertical: 0.95, horizontal: 0.25, delay: 6 }
        ],
        activePreset: 'M762',
        range: {
            aimX: 0, aimY: 0, holes: [], tracers: [], shots: 0, burst: 0,
            fireTimer: 0, engineTimer: 0, muzzle: 0, last: null, kick: 0,
            leftHeld: false, rightHeld: false, wasFiring: false
        }
    };

    /* ============ TABS ============ */
    $$('.app-tab').forEach((tab) => {
        tab.addEventListener('click', () => {
            $$('.app-tab').forEach((b) => {
                const on = b === tab;
                b.classList.toggle('active', on);
                b.setAttribute('aria-selected', String(on));
            });
            $$('.app-page').forEach((p) => {
                p.classList.toggle('active', p.dataset.page === tab.dataset.tab);
            });
        });
    });

    /* ============ SWITCHES ============ */
    const switchHandlers = {
        stealth: (on) => { state.stealth = on; },
        crosshairEnabled: (on) => { state.crosshair.enabled = on; },
        hideAds: (on) => { state.crosshair.hideOnAds = on; },
        fov: (on) => { state.crosshair.fov = on; },
        statsEnabled: (on) => { state.stats.enabled = on; syncSwitches(); },
        calibEnabled: (on) => { state.calib.enabled = on; updateCalib(); },
        calibHud: (on) => { state.calib.hud = on; },
        startup: (on) => { state.flags.startup = on; toast('Setting saved'); },
        minTray: (on) => { state.flags.minTray = on; toast('Setting saved'); },
        startMin: (on) => { state.flags.startMin = on; toast('Setting saved'); },
        pauseMenus: (on) => { state.flags.pauseMenus = on; toast('Setting saved'); }
    };

    function setSwitch(el, on) {
        el.classList.toggle('on', on);
        el.setAttribute('aria-checked', String(on));
    }

    function syncSwitches() {
        const map = {
            stealth: state.stealth,
            crosshairEnabled: state.crosshair.enabled,
            hideAds: state.crosshair.hideOnAds,
            fov: state.crosshair.fov,
            statsEnabled: state.stats.enabled,
            calibEnabled: state.calib.enabled,
            calibHud: state.calib.hud,
            startup: state.flags.startup,
            minTray: state.flags.minTray,
            startMin: state.flags.startMin,
            pauseMenus: state.flags.pauseMenus
        };
        $$('.switch[data-switch]').forEach((el) => {
            const key = el.dataset.switch;
            if (key in map) setSwitch(el, !!map[key]);
        });
    }

    $$('.switch[data-switch]').forEach((el) => {
        el.addEventListener('click', () => {
            const on = !el.classList.contains('on');
            setSwitch(el, on);
            const fn = switchHandlers[el.dataset.switch];
            if (fn) fn(on);
        });
    });

    /* ============ SLIDERS AND FIELDS (linked across page) ============ */
    const f2 = (v) => v.toFixed(2);
    const f0 = (v) => String(Math.round(v));
    const rangeLinks = {};

    function syncOut(key) {
        const link = rangeLinks[key];
        if (!link) return;
        $$(`[data-out="${key}"]`).forEach((o) => {
            o.textContent = link.format ? link.format(link.value) : String(link.value);
        });
    }

    function setRange(key, value) {
        const link = rangeLinks[key];
        if (!link) return;
        link.value = value;
        link.inputs.forEach((i) => { i.value = String(value); });
        syncOut(key);
    }

    function linkRange(id, key, apply, format) {
        const input = $('#' + id);
        if (!input) return;
        if (!rangeLinks[key]) rangeLinks[key] = { inputs: [], value: parseFloat(input.value), apply: null, format: null };
        const link = rangeLinks[key];
        link.inputs.push(input);
        if (apply) link.apply = apply;
        if (format) link.format = format;
        input.addEventListener('input', () => {
            const v = parseFloat(input.value);
            link.value = v;
            link.inputs.forEach((i) => { if (i !== input) i.value = input.value; });
            if (link.apply) link.apply(v);
            syncOut(key);
            updateRangeRates();
        });
        link.value = parseFloat(input.value);
        syncOut(key);
    }

    linkRange('sVertical', 'vertical', (v) => { state.vertical = v; updateCalib(); }, f2);
    linkRange('sHorizontal', 'horizontal', (v) => { state.horizontal = v; }, f2);
    linkRange('sDelay', 'delay', (v) => { state.delay = v; }, f0);
    linkRange('rVertical', 'vertical');
    linkRange('rHorizontal', 'horizontal');
    linkRange('rDelay', 'delay');

    linkRange('cSize', 'cSize', (v) => { state.crosshair.size = v; }, f0);
    linkRange('cStroke', 'cStroke', (v) => { state.crosshair.stroke = v; }, f0);
    linkRange('cGap', 'cGap', (v) => { state.crosshair.gap = v; }, f0);
    linkRange('cOpacity', 'cOpacity', (v) => { state.crosshair.opacity = v; }, f0);
    linkRange('cFovSize', 'cFovSize', (v) => { state.crosshair.fovSize = v; }, f0);

    linkRange('calCrouch', 'calCrouch', (v) => { state.calib.crouch = v; updateCalib(); }, f2);
    linkRange('calStep', 'calStep', (v) => { state.calib.step = v; updateCalib(); }, f2);
    linkRange('calGlobal', 'calGlobal', (v) => { state.calib.global = v; updateCalib(); }, f2);

    linkRange('stSize', 'stSize', (v) => { state.stats.size = v; }, f0);
    linkRange('stX', 'stX', (v) => { state.stats.x = v; }, f0);
    linkRange('stY', 'stY', (v) => { state.stats.y = v; }, f0);

    linkRange('setOpacity', 'setOpacity', (v) => {
        state.appOpacity = v / 100;
        $$('#preview .js-preview').forEach((c) => { c.style.opacity = String(state.appOpacity); });
    }, f0);

    function bindRadio(name, apply) {
        $$(`input[name="${name}"]`).forEach((radio) => {
            radio.addEventListener('change', () => {
                if (radio.checked) apply(radio.value);
            });
        });
    }

    bindRadio('activation', (v) => {
        state.mode = v;
        toast(v === 'rightLeft' ? 'Mode: Right + Left' : 'Mode: Left Only');
    });

    function bindSelect(id, apply) {
        const el = $('#' + id);
        if (!el) return;
        el.addEventListener('change', () => apply(el.value));
    }

    bindSelect('cShape', (v) => { state.crosshair.shape = v; });
    bindSelect('cColor', (v) => { state.crosshair.color = v; });
    bindSelect('stColor', (v) => { state.stats.color = v; });
    bindSelect('setPriority', () => { toast('Setting saved'); });

    const cDot = $('#cDot');
    if (cDot) cDot.addEventListener('change', () => { state.crosshair.dot = cDot.checked; });

    const cOutline = $('#cOutline');
    if (cOutline) cOutline.addEventListener('change', () => { state.crosshair.outline = cOutline.checked; });

    function updateCalib() {
        const global = state.calib.enabled ? state.calib.global : 1;
        const pull = state.vertical * global;
        const crouched = pull * (state.calib.enabled ? state.calib.crouch : 1);
        const up = state.vertical + (state.calib.enabled ? state.calib.step : 0);
        const $pull = $('#livePull');
        const $crouch = $('#liveCrouch');
        const $up = $('#liveUp');
        if ($pull) $pull.textContent = pull.toFixed(2);
        if ($crouch) $crouch.textContent = crouched.toFixed(2);
        if ($up) $up.textContent = up.toFixed(2);
        updateRangeRates();
    }

    /* ============ PRESETS ============ */
    const presetList = $('#presetList');
    const presetName = $('#presetName');

    function renderPresets() {
        if (!presetList) return;
        presetList.innerHTML = state.presets.map((p, i) => `
            <li class="${p.name === state.activePreset ? 'active' : ''}">
                <div>
                    <strong>${escapeHtml(p.name)}</strong>
                    <small>V ${p.vertical.toFixed(2)} · H ${p.horizontal.toFixed(2)} · ${Math.round(p.delay)} ms</small>
                </div>
                <span class="preset-actions">
                    <button class="btn-mini" data-load="${i}">Load</button>
                    <button class="btn-mini danger" data-del="${i}">Delete</button>
                </span>
            </li>`).join('');
    }

    function syncRecoilInputs() {
        setRange('vertical', state.vertical);
        setRange('horizontal', state.horizontal);
        setRange('delay', state.delay);
        updateCalib();
    }

    function loadPreset(index) {
        const p = state.presets[index];
        if (!p) return;
        state.vertical = p.vertical;
        state.horizontal = p.horizontal;
        state.delay = p.delay;
        state.activePreset = p.name;
        syncRecoilInputs();
        renderPresets();
        if (presetName) presetName.value = p.name;
        toast(`Preset loaded: ${p.name}`);
    }

    if (presetList) {
        presetList.addEventListener('click', (e) => {
            const loadBtn = e.target.closest('[data-load]');
            const delBtn = e.target.closest('[data-del]');
            if (loadBtn) loadPreset(Number(loadBtn.dataset.load));
            if (delBtn) {
                const i = Number(delBtn.dataset.del);
                const p = state.presets[i];
                if (!p) return;
                state.presets.splice(i, 1);
                if (state.activePreset === p.name) state.activePreset = '';
                renderPresets();
                toast(`Preset deleted: ${p.name}`);
            }
        });
    }

    const btnSavePreset = $('#btnSavePreset');
    if (btnSavePreset) {
        btnSavePreset.addEventListener('click', () => {
            const name = (presetName && presetName.value || '').trim();
            if (!name) {
                toast('Type a preset name first');
                if (presetName) presetName.focus();
                return;
            }
            if (name.length > 24) {
                toast('Preset name is too long');
                return;
            }
            const existing = state.presets.find((p) => p.name.toLowerCase() === name.toLowerCase());
            if (existing) {
                existing.vertical = state.vertical;
                existing.horizontal = state.horizontal;
                existing.delay = state.delay;
                state.activePreset = existing.name;
                toast(`Preset updated: ${existing.name}`);
            } else {
                state.presets.push({ name, vertical: state.vertical, horizontal: state.horizontal, delay: state.delay });
                state.activePreset = name;
                toast(`Preset saved: ${name}`);
            }
            renderPresets();
        });
    }

    /* ============ ENGINE TOGGLE ============ */
    const engineBtn = $('#engineToggle');
    const engineLabel = $('#engineLabel');
    const engineIconUse = engineBtn ? engineBtn.querySelector('use') : null;
    const appStatus = $('#appStatus');
    const appStatusDot = $('#appStatusDot');

    function syncEngine() {
        if (engineLabel) engineLabel.textContent = state.engine ? 'Stop engine' : 'Start engine';
        if (engineIconUse) engineIconUse.setAttribute('href', state.engine ? '#i-stop' : '#i-play');
        $$('[data-engine-badge]').forEach((b) => {
            b.textContent = state.engine ? 'Active' : 'Offline';
            b.classList.toggle('active', state.engine);
            b.classList.toggle('offline', !state.engine);
        });
        if (appStatus) appStatus.textContent = state.engine ? 'Engine running' : 'Engine ready';
        if (appStatusDot) {
            appStatusDot.classList.toggle('on', state.engine);
            appStatusDot.classList.toggle('off', !state.engine);
        }
        const rLabel = $('#rangeEngineLabel');
        if (rLabel) rLabel.textContent = state.engine ? 'Stop engine' : 'Start engine';
        const rIcon = $('#rangeEngineIcon');
        if (rIcon) rIcon.setAttribute('href', state.engine ? '#i-stop' : '#i-play');
        const rSwitch = $('#rangeEngineSwitch');
        if (rSwitch) {
            rSwitch.classList.toggle('on', state.engine);
            rSwitch.setAttribute('aria-checked', String(state.engine));
        }
    }

    function setEngine(on) {
        state.engine = on;
        recoil.path = [];
        recoil.timer = 0;
        syncEngine();
        toast(on ? 'Engine on' : 'Engine off');
    }

    if (engineBtn) engineBtn.addEventListener('click', () => setEngine(!state.engine));
    const rangeEngineBtn = $('#rangeEngineToggle');
    if (rangeEngineBtn) rangeEngineBtn.addEventListener('click', () => setEngine(!state.engine));
    const rangeEngineSwitch = $('#rangeEngineSwitch');
    if (rangeEngineSwitch) rangeEngineSwitch.addEventListener('click', () => setEngine(!state.engine));
    const rangeResetBtn = $('#rangeReset');
    if (rangeResetBtn) rangeResetBtn.addEventListener('click', () => resetRange());

    /* ============ ADS HOLD (Right Click on demo canvas) ============ */
    const demoCanvas = $('#demoCanvas');
    if (demoCanvas) {
        demoCanvas.addEventListener('contextmenu', (e) => e.preventDefault());
        demoCanvas.addEventListener('pointerdown', (e) => {
            if (e.button === 2) { state.ads = true; demoCanvas.setPointerCapture(e.pointerId); }
        });
        const endAds = () => { state.ads = false; };
        demoCanvas.addEventListener('pointerup', endAds);
        demoCanvas.addEventListener('pointercancel', endAds);
        demoCanvas.addEventListener('lostpointercapture', endAds);
    }

    /* ============ CANVAS PREVIEW ============ */
    const canvases = $$('canvas.js-preview');
    const recoil = { path: [], timer: 0, last: performance.now() };

    function fitCanvas(canvas) {
        const dpr = Math.min(window.devicePixelRatio || 1, 2);
        const rect = canvas.getBoundingClientRect();
        const w = Math.max(1, Math.round(rect.width || 320));
        const h = Math.max(1, Math.round(rect.height || 320));
        const pw = Math.round(w * dpr);
        const ph = Math.round(h * dpr);
        if (canvas.width !== pw || canvas.height !== ph) {
            canvas.width = pw;
            canvas.height = ph;
        }
        return { w, h, dpr };
    }

    function previewBg() {
        const val = getComputedStyle(root).getPropertyValue('--preview').trim();
        return val || '#0B0B0D';
    }

    function drawCrosshair(ctx, cx, cy, k, ch) {
        const color = COLORS[ch.color] || COLORS.red;
        const arm = ch.size * 1.9 * k;
        const gap = ch.gap * 1.9 * k;
        const baseLw = Math.max(1, ch.stroke * 1.25 * k);

        const pass = (stroke, fill, lwMul) => {
            ctx.strokeStyle = stroke;
            ctx.fillStyle = fill;
            ctx.lineWidth = baseLw * lwMul;
            ctx.lineCap = 'butt';

            const arms = () => {
                ctx.beginPath();
                ctx.moveTo(cx, cy - gap - arm);
                ctx.lineTo(cx, cy - gap);
                ctx.moveTo(cx, cy + gap);
                ctx.lineTo(cx, cy + gap + arm);
                ctx.moveTo(cx - gap - arm, cy);
                ctx.lineTo(cx - gap, cy);
                ctx.moveTo(cx + gap, cy);
                ctx.lineTo(cx + gap + arm, cy);
                ctx.stroke();
            };
            const circleR = Math.max(arm, gap + 6 * k);
            const circle = () => {
                ctx.beginPath();
                ctx.arc(cx, cy, circleR, 0, Math.PI * 2);
                ctx.stroke();
            };
            const dot = () => {
                ctx.beginPath();
                ctx.arc(cx, cy, Math.max(1.4 * k, baseLw * 0.85) * lwMul, 0, Math.PI * 2);
                ctx.fill();
            };

            if (ch.shape === 'cross') arms();
            else if (ch.shape === 'circle') circle();
            else if (ch.shape === 'dot') dot();
            else if (ch.shape === 'crossCircle') { arms(); circle(); }
            else if (ch.shape === 'crossDot') { arms(); dot(); }

            if (ch.dot && ch.shape !== 'dot' && ch.shape !== 'crossDot') dot();
        };

        if (ch.outline) pass('rgba(0,0,0,0.9)', 'rgba(0,0,0,0.9)', 2.4);
        pass(color, color, 1);
    }

    function drawPreview(canvas, now) {
        const { w, h, dpr } = fitCanvas(canvas);
        const ctx = canvas.getContext('2d');
        if (!ctx) return;
        ctx.setTransform(dpr, 0, 0, dpr, 0, 0);

        const bg = previewBg();
        ctx.globalAlpha = 1;
        ctx.fillStyle = bg;
        ctx.fillRect(0, 0, w, h);

        const cx = w / 2;
        const cy = h / 2;
        const k = w / 320;
        const ch = state.crosshair;

        // FOV ring
        if (ch.fov) {
            const r = Math.min((ch.fovSize / 1080) * Math.max(w, h) * 1.7, w * 0.46);
            ctx.globalAlpha = 0.7;
            ctx.strokeStyle = 'rgba(240,236,229,0.55)';
            ctx.lineWidth = Math.max(1, 1 * k);
            ctx.beginPath();
            ctx.arc(cx, cy, r, 0, Math.PI * 2);
            ctx.stroke();
            ctx.globalAlpha = 1;
        }

        // Recoil pull path (only shows while the engine is on)
        if (state.engine) {
            const stepY = state.vertical * 5.6 * k;
            const stepX = state.horizontal * 5.6 * k;
            const maxLen = w * 0.36;
            const maxSteps = Math.max(4, Math.floor(maxLen / Math.max(0.5, Math.hypot(stepX, stepY))));

            if (recoil.path.length > 0) {
                ctx.globalAlpha = 0.85;
                ctx.strokeStyle = 'rgba(92,141,240,0.55)';
                ctx.lineWidth = Math.max(1, 1 * k);
                ctx.beginPath();
                ctx.moveTo(cx, cy);
                for (const p of recoil.path) ctx.lineTo(cx + p.x * k, cy + p.y * k);
                ctx.stroke();

                ctx.fillStyle = 'rgba(126,166,245,0.95)';
                for (const p of recoil.path) {
                    ctx.beginPath();
                    ctx.arc(cx + p.x * k, cy + p.y * k, Math.max(1.2 * k, 1.3 * k), 0, Math.PI * 2);
                    ctx.fill();
                }

                const last = recoil.path[recoil.path.length - 1];
                ctx.strokeStyle = 'rgba(240,236,229,0.85)';
                ctx.lineWidth = Math.max(1, 1 * k);
                ctx.beginPath();
                ctx.arc(cx + last.x * k, cy + last.y * k, 3.4 * k, 0, Math.PI * 2);
                ctx.stroke();
                ctx.globalAlpha = 1;

                // Trim the path if it is longer than the preview allows
                if (recoil.path.length > maxSteps) {
                    recoil.path.shift();
                }
            }
        }

        // Crosshair
        const adsHide = ch.hideOnAds && state.ads;
        if (ch.enabled && !adsHide) {
            ctx.globalAlpha = clamp(ch.opacity / 100, 0.1, 1);
            drawCrosshair(ctx, cx, cy, k, ch);
            ctx.globalAlpha = 1;
        }

        // Stats overlay
        if (state.stats.enabled) {
            const st = state.stats;
            const size = Math.max(7, st.size * 1.15 * k);
            const col = COLORS[st.color] || COLORS.red;
            ctx.globalAlpha = 0.92;
            ctx.fillStyle = col;
            ctx.font = `600 ${size}px Inter, sans-serif`;
            ctx.textBaseline = 'top';
            const x = (st.x / 100) * w;
            const y = (st.y / 100) * h;
            const eff = state.vertical * (state.calib.enabled ? state.calib.global : 1);
            ctx.fillText(`PULL  V ${eff.toFixed(2)}  H ${state.horizontal.toFixed(2)}`, x, y);
            ctx.fillText(`DELAY ${Math.round(state.delay)} ms  ENGINE ${state.engine ? 'ON' : 'OFF'}`, x, y + size * 1.35);
            ctx.globalAlpha = 1;
        }
    }

    /* ============ FIRING RANGE (virtual M416) ============ */
    const rangeCanvas = $('#rangeCanvas');
    const RANGE = {
        gainV: 0.70,
        gainH: 0.35,
        shotMs: 86,
        climb: 8.6,
        minX: -330, maxX: 330, minY: -180, maxY: 120,
        muzzle: { x: 156, y: 78 },
        pattern: [0.6, -0.5, 1.0, -0.9, 1.4, 0.8, -1.2, 1.6, 0.7, -1.3, 1.0, 1.5, -0.8, 0.5, -1.1, 0.9]
    };
    let rangeUiTimer = 0;

    function resetRange() {
        const r = state.range;
        r.holes = [];
        r.tracers = [];
        r.shots = 0;
        r.aimX = 0;
        r.aimY = 0;
        r.burst = 0;
        r.fireTimer = 0;
        r.engineTimer = 0;
        r.muzzle = 0;
        r.last = null;
        r.kick = 0;
        const sc = $('#rangeShots'); if (sc) sc.textContent = '0';
        const of = $('#rangeOffset'); if (of) of.textContent = '0 px';
        const ls = $('#rangeLast'); if (ls) ls.textContent = '\u2014';
        toast('Wall reset');
    }

    function updateRangeRates() {
        const pullEl = $('#rangePullRate');
        const netEl = $('#rangeNetRate');
        if (!pullEl && !netEl) return;
        const global = state.calib.enabled ? state.calib.global : 1;
        const pullRate = (1000 / state.delay) * state.vertical * RANGE.gainV * global;
        const climbRate = (1000 / RANGE.shotMs) * RANGE.climb;
        if (pullEl) pullEl.textContent = Math.round(pullRate) + ' px/s';
        if (netEl) {
            const diff = pullRate - climbRate;
            const word = Math.abs(diff) < 12 ? 'held' : (diff > 0 ? 'pulls down' : 'climbs up');
            netEl.textContent = (diff >= 0 ? '+' : '') + Math.round(diff) + ' px/s (' + word + ')';
        }
    }

    function fireShot(now) {
        const r = state.range;
        const idx = r.burst % RANGE.pattern.length;
        r.burst++;
        // M416 style recoil: strong climb up plus small side to side sway
        const kickY = RANGE.climb + (Math.random() * 2.6 - 0.8);
        const kickX = RANGE.pattern[idx] * 2.2 + (Math.random() * 2 - 1) * 1.1;
        r.aimY -= kickY;
        r.aimX += kickX;

        const hitX = clamp(r.aimX + (Math.random() * 2 - 1) * 1.6, RANGE.minX, RANGE.maxX);
        const hitY = clamp(r.aimY + (Math.random() * 2 - 1) * 1.6, RANGE.minY, RANGE.maxY);
        r.holes.push({ x: hitX, y: hitY });
        if (r.holes.length > 220) r.holes.shift();
        r.tracers.push({ x: hitX, y: hitY, t: now });
        r.muzzle = 55;
        r.kick = 1;
        r.shots++;
        const dist = Math.hypot(hitX, hitY);
        r.last = { x: hitX, y: hitY, dist };
        const sc = $('#rangeShots'); if (sc) sc.textContent = String(r.shots);
        const ls = $('#rangeLast'); if (ls) ls.textContent = Math.round(dist) + ' px from center';
    }

    function updateRange(dt, now) {
        const r = state.range;
        const fireHeld = r.leftHeld;

        if (fireHeld) {
            if (!r.wasFiring) r.fireTimer = RANGE.shotMs;
            r.fireTimer += dt;
            let guard = 0;
            while (r.fireTimer >= RANGE.shotMs && guard < 4) {
                r.fireTimer -= RANGE.shotMs;
                guard++;
                fireShot(now);
            }
        } else {
            r.fireTimer = 0;
            if (r.wasFiring) r.burst = 0;
        }
        r.wasFiring = fireHeld;

        // Engine pull runs while you fire, one step each cycle delay tick
        if (state.engine && fireHeld) {
            const global = state.calib.enabled ? state.calib.global : 1;
            r.engineTimer += dt;
            let ticks = 0;
            while (r.engineTimer >= state.delay && ticks < 400) {
                r.engineTimer -= state.delay;
                ticks++;
            }
            if (ticks > 0) {
                r.aimY += ticks * state.vertical * RANGE.gainV * global;
                r.aimX += ticks * state.horizontal * RANGE.gainH * global;
            }
        } else {
            r.engineTimer = 0;
        }

        r.aimX = clamp(r.aimX, RANGE.minX, RANGE.maxX);
        r.aimY = clamp(r.aimY, RANGE.minY, RANGE.maxY);

        if (r.tracers.length) r.tracers = r.tracers.filter((t) => now - t.t < 90);
        if (r.muzzle > 0) r.muzzle = Math.max(0, r.muzzle - dt);
        r.kick *= Math.exp(-dt / 55);
        if (r.kick < 0.002) r.kick = 0;

        rangeUiTimer += dt;
        if (rangeUiTimer >= 120) {
            rangeUiTimer = 0;
            const of = $('#rangeOffset');
            if (of) of.textContent = Math.round(Math.hypot(r.aimX, r.aimY)) + ' px';
        }
    }

    function drawRange(now) {
        if (!rangeCanvas) return;
        const { w, h, dpr } = fitCanvas(rangeCanvas);
        const ctx = rangeCanvas.getContext('2d');
        if (!ctx) return;
        ctx.setTransform((dpr * w) / 960, 0, 0, (dpr * h) / 540, 0, 0);
        const r = state.range;

        const lgrad = (x0, y0, x1, y1, stops) => {
            const g = ctx.createLinearGradient(x0, y0, x1, y1);
            for (const s of stops) g.addColorStop(s[0], s[1]);
            return g;
        };
        const rr = (x, y, ww, hh, rad) => {
            ctx.beginPath();
            ctx.moveTo(x + rad, y);
            ctx.lineTo(x + ww - rad, y);
            ctx.quadraticCurveTo(x + ww, y, x + ww, y + rad);
            ctx.lineTo(x + ww, y + hh - rad);
            ctx.quadraticCurveTo(x + ww, y + hh, x + ww - rad, y + hh);
            ctx.lineTo(x + rad, y + hh);
            ctx.quadraticCurveTo(x, y + hh, x, y + hh - rad);
            ctx.lineTo(x, y + rad);
            ctx.quadraticCurveTo(x, y, x + rad, y);
            ctx.closePath();
        };

        /* ---------- 3D room ---------- */
        ctx.fillStyle = '#121214';
        ctx.fillRect(0, 0, 960, 540);

        // ceiling
        ctx.fillStyle = '#19191C';
        ctx.beginPath(); ctx.moveTo(0, 0); ctx.lineTo(960, 0); ctx.lineTo(870, 40); ctx.lineTo(90, 40); ctx.closePath(); ctx.fill();

        // side walls
        const sideGradL = lgrad(0, 0, 90, 0, [[0, '#141416'], [1, '#1E1E22']]);
        ctx.fillStyle = sideGradL;
        ctx.beginPath(); ctx.moveTo(0, 0); ctx.lineTo(90, 40); ctx.lineTo(90, 430); ctx.lineTo(0, 540); ctx.closePath(); ctx.fill();
        const sideGradR = lgrad(960, 0, 870, 0, [[0, '#141416'], [1, '#1E1E22']]);
        ctx.fillStyle = sideGradR;
        ctx.beginPath(); ctx.moveTo(960, 0); ctx.lineTo(870, 40); ctx.lineTo(870, 430); ctx.lineTo(960, 540); ctx.closePath(); ctx.fill();
        ctx.strokeStyle = '#28282D';
        ctx.lineWidth = 1.4;
        for (let i = 1; i < 5; i++) {
            const t = i / 5;
            ctx.beginPath(); ctx.moveTo(90 * t, 40 * t); ctx.lineTo(90 * t, 540 - 110 * t); ctx.stroke();
            ctx.beginPath(); ctx.moveTo(960 - 90 * t, 40 * t); ctx.lineTo(960 - 90 * t, 540 - 110 * t); ctx.stroke();
        }

        // back wall
        ctx.fillStyle = '#25252A';
        ctx.fillRect(90, 40, 780, 390);
        ctx.strokeStyle = '#2E2E33';
        ctx.lineWidth = 1.3;
        for (let x = 150; x < 870; x += 120) { ctx.beginPath(); ctx.moveTo(x, 40); ctx.lineTo(x, 430); ctx.stroke(); }
        for (let y = 105; y < 430; y += 108) { ctx.beginPath(); ctx.moveTo(90, y); ctx.lineTo(870, y); ctx.stroke(); }
        const wallShade = lgrad(0, 40, 0, 430, [
            [0, 'rgba(0,0,0,0.30)'], [0.25, 'rgba(0,0,0,0)'],
            [0.82, 'rgba(0,0,0,0)'], [1, 'rgba(0,0,0,0.34)']
        ]);
        ctx.fillStyle = wallShade;
        ctx.fillRect(90, 40, 780, 390);
        ctx.strokeStyle = '#19191C';
        ctx.lineWidth = 2;
        ctx.strokeRect(90, 40, 780, 390);

        // floor
        ctx.fillStyle = lgrad(0, 430, 0, 540, [[0, '#1B1B1E'], [1, '#101012']]);
        ctx.beginPath(); ctx.moveTo(90, 430); ctx.lineTo(870, 430); ctx.lineTo(960, 540); ctx.lineTo(0, 540); ctx.closePath(); ctx.fill();
        ctx.strokeStyle = 'rgba(255,255,255,0.05)';
        ctx.lineWidth = 1.2;
        const floorT = (430 - 270) / (540 - 270);
        for (let i = -7; i <= 7; i++) {
            const xb = 480 + i * 140;
            ctx.beginPath();
            ctx.moveTo(480 + (xb - 480) * floorT, 430);
            ctx.lineTo(xb, 540);
            ctx.stroke();
        }
        for (const yy of [462, 496, 526]) {
            const tt = (yy - 430) / 110;
            ctx.beginPath();
            ctx.moveTo(90 * (1 - tt), yy);
            ctx.lineTo(960 - 90 * (1 - tt), yy);
            ctx.stroke();
        }
        ctx.strokeStyle = '#1A1A1D';
        ctx.lineWidth = 2;
        ctx.beginPath(); ctx.moveTo(0, 430); ctx.lineTo(90, 430); ctx.stroke();
        ctx.beginPath(); ctx.moveTo(870, 430); ctx.lineTo(960, 430); ctx.stroke();

        /* ---------- target board ---------- */
        const bx = 480;
        const by = 270;
        const boardR = 138;
        ctx.fillStyle = 'rgba(0,0,0,0.38)';
        ctx.beginPath(); ctx.arc(bx + 5, by + 7, boardR + 2, 0, Math.PI * 2); ctx.fill();
        const boardGrad = ctx.createRadialGradient(bx - 36, by - 42, 12, bx, by, boardR);
        boardGrad.addColorStop(0, '#F4EDDD');
        boardGrad.addColorStop(0.65, '#E6DCC8');
        boardGrad.addColorStop(1, '#CFC4AE');
        ctx.fillStyle = boardGrad;
        ctx.beginPath(); ctx.arc(bx, by, boardR, 0, Math.PI * 2); ctx.fill();
        ctx.strokeStyle = '#B3A892';
        ctx.lineWidth = 4;
        ctx.beginPath(); ctx.arc(bx, by, boardR - 2, 0, Math.PI * 2); ctx.stroke();
        ctx.lineWidth = 2;
        [108, 80, 52, 26].forEach((rad, i) => {
            ctx.strokeStyle = i % 2 === 0 ? '#8E8574' : '#A99C86';
            ctx.beginPath(); ctx.arc(bx, by, rad, 0, Math.PI * 2); ctx.stroke();
        });
        ctx.fillStyle = ctx.createRadialGradient(bx - 4, by - 5, 1, bx, by, 14);
        ctx.fillStyle = '#C43A31';
        ctx.beginPath(); ctx.arc(bx, by, 14, 0, Math.PI * 2); ctx.fill();
        ctx.strokeStyle = '#8E2A24';
        ctx.lineWidth = 1.5;
        ctx.beginPath(); ctx.arc(bx, by, 14, 0, Math.PI * 2); ctx.stroke();

        /* ---------- bullet holes ---------- */
        for (const hole of r.holes) {
            const hx = bx + hole.x;
            const hy = by + hole.y;
            ctx.fillStyle = 'rgba(0,0,0,0.35)';
            ctx.beginPath(); ctx.arc(hx + 0.8, hy + 1.0, 5.6, 0, Math.PI * 2); ctx.fill();
            ctx.fillStyle = '#1A1A1D';
            ctx.beginPath(); ctx.arc(hx, hy, 4.8, 0, Math.PI * 2); ctx.fill();
            ctx.fillStyle = '#070708';
            ctx.beginPath(); ctx.arc(hx, hy, 2.5, 0, Math.PI * 2); ctx.fill();
            ctx.strokeStyle = 'rgba(240,236,229,0.30)';
            ctx.lineWidth = 0.9;
            ctx.beginPath(); ctx.arc(hx, hy, 5.7, Math.PI, Math.PI * 1.5); ctx.stroke();
        }

        /* ---------- weapon transform (sway + recoil kick) ---------- */
        const a = Math.atan2(RANGE.muzzle.y, RANGE.muzzle.x);
        const swingX = Math.sin(now / 900) * 2.0 + r.aimX * 0.05;
        const swingY = Math.cos(now / 1150) * 1.6 + r.aimY * 0.05;
        const kick = r.kick;
        const mx = bx + RANGE.muzzle.x + swingX + Math.cos(a) * kick * 12;
        const my = by + RANGE.muzzle.y + swingY + Math.sin(a) * kick * 12;

        // tracers from the muzzle to each hit
        for (const tr of r.tracers) {
            const life = clamp(1 - (now - tr.t) / 90, 0, 1);
            ctx.strokeStyle = 'rgba(243,227,179,' + (life * 0.85).toFixed(2) + ')';
            ctx.lineWidth = 2;
            ctx.beginPath();
            ctx.moveTo(mx, my);
            ctx.lineTo(bx + tr.x, by + tr.y);
            ctx.stroke();
        }

        /* ---------- first person rifle + hands ---------- */
        ctx.save();
        ctx.translate(mx, my);
        ctx.rotate(a + kick * 0.035);
        ctx.translate(kick * 10, 0);

        const partStroke = '#101012';
        const ink = (lw) => { ctx.strokeStyle = partStroke; ctx.lineWidth = lw || 1.4; ctx.stroke(); };

        // stock and buffer tube
        ctx.fillStyle = lgrad(430, -26, 430, 30, [[0, '#34343C'], [0.3, '#24242A'], [1, '#131316']]);
        rr(430, -24, 175, 48, 10); ctx.fill(); ink(1.6);
        ctx.fillStyle = lgrad(430, -26, 430, -14, [[0, 'rgba(255,255,255,0.16)'], [1, 'rgba(255,255,255,0)']]);
        rr(438, -23, 120, 10, 5); ctx.fill();
        ctx.fillStyle = lgrad(330, -12, 330, 10, [[0, '#3D3D46'], [0.5, '#28282E'], [1, '#141417']]);
        rr(326, -12, 112, 22, 4); ctx.fill(); ink(1.4);

        // grip and trigger guard
        ctx.fillStyle = lgrad(300, 24, 352, 92, [[0, '#34343B'], [0.55, '#232329'], [1, '#121215']]);
        ctx.beginPath();
        ctx.moveTo(298, 22); ctx.lineTo(342, 22); ctx.lineTo(362, 86); ctx.lineTo(326, 96);
        ctx.closePath(); ctx.fill(); ink(1.5);
        ctx.strokeStyle = '#19191D';
        ctx.lineWidth = 3;
        ctx.beginPath(); ctx.moveTo(288, 26); ctx.quadraticCurveTo(292, 62, 338, 58); ctx.stroke();
        ctx.fillStyle = '#2E2E35';
        ctx.beginPath(); ctx.moveTo(304, 28); ctx.quadraticCurveTo(302, 44, 312, 50); ctx.lineTo(318, 46); ctx.quadraticCurveTo(312, 38, 314, 28); ctx.closePath(); ctx.fill();

        // magazine
        ctx.fillStyle = lgrad(236, 26, 310, 116, [[0, '#40404A'], [0.4, '#2C2C33'], [1, '#141417']]);
        ctx.beginPath();
        ctx.moveTo(230, 22);
        ctx.lineTo(286, 22);
        ctx.bezierCurveTo(294, 52, 304, 80, 316, 108);
        ctx.lineTo(276, 120);
        ctx.bezierCurveTo(264, 90, 248, 56, 230, 22);
        ctx.closePath(); ctx.fill(); ink(1.6);
        ctx.strokeStyle = 'rgba(0,0,0,0.35)';
        ctx.lineWidth = 1.6;
        for (const off of [0.34, 0.62, 0.88]) {
            ctx.beginPath();
            ctx.moveTo(236 + off * 50, 26 + off * 40);
            ctx.quadraticCurveTo(252 + off * 36, 34 + off * 62, 280 + off * 24, 44 + off * 66);
            ctx.stroke();
        }
        ctx.strokeStyle = 'rgba(255,255,255,0.12)';
        ctx.lineWidth = 2;
        ctx.beginPath(); ctx.moveTo(274, 26); ctx.bezierCurveTo(286, 56, 296, 84, 306, 104); ctx.stroke();

        // receiver
        ctx.fillStyle = lgrad(0, -24, 0, 28, [[0, '#4C4C56'], [0.16, '#3B3B43'], [0.52, '#2A2A31'], [1, '#16161A']]);
        rr(204, -20, 128, 46, 5); ctx.fill(); ink(1.8);
        // receiver top bevel highlight
        ctx.fillStyle = 'rgba(255,255,255,0.10)';
        rr(210, -19, 114, 7, 3); ctx.fill();
        // ejection port
        ctx.fillStyle = '#0D0D10';
        rr(246, -12, 42, 11, 3); ctx.fill();
        ctx.fillStyle = 'rgba(255,255,255,0.10)';
        rr(248, -12, 38, 2, 1); ctx.fill();
        // brass deflector
        ctx.fillStyle = '#34343C';
        ctx.beginPath(); ctx.moveTo(290, -14); ctx.lineTo(300, -10); ctx.lineTo(298, 2); ctx.lineTo(290, -2); ctx.closePath(); ctx.fill();
        // charging handle
        ctx.fillStyle = lgrad(0, -22, 0, -8, [[0, '#4A4A54'], [1, '#1D1D21']]);
        rr(322, -22, 16, 12, 3); ctx.fill(); ink(1.4);
        // pins and bolt catch
        ctx.fillStyle = '#151518';
        for (const pin of [[224, 10], [236, 12], [306, 8]]) {
            ctx.beginPath(); ctx.arc(pin[0], pin[1], 2.6, 0, Math.PI * 2); ctx.fill();
            ctx.strokeStyle = 'rgba(255,255,255,0.14)'; ctx.lineWidth = 0.8;
            ctx.beginPath(); ctx.arc(pin[0], pin[1], 2.6, 0, Math.PI * 2); ctx.stroke();
        }
        ctx.fillStyle = '#34343C';
        rr(242, 4, 14, 14, 2); ctx.fill(); ink(1.2);
        // selector lever
        ctx.fillStyle = '#3F3F48';
        rr(268, 2, 22, 6, 3); ctx.fill(); ink(1);

        // holographic sight on top rail
        ctx.fillStyle = lgrad(0, -34, 0, -26, [[0, '#3C3C45'], [1, '#19191D']]);
        rr(242, -34, 66, 10, 3); ctx.fill(); ink(1.4);
        ctx.fillStyle = lgrad(0, -70, 0, -34, [[0, '#3F3F48'], [0.5, '#26262C'], [1, '#16161A']]);
        rr(244, -70, 62, 38, 5); ctx.fill(); ink(1.6);
        // sight hood arms
        ctx.fillStyle = '#212127';
        rr(249, -65, 7, 28, 3); ctx.fill();
        rr(294, -65, 7, 28, 3); ctx.fill();
        // glass
        ctx.fillStyle = lgrad(252, -66, 292, -36, [[0, 'rgba(110,160,235,0.24)'], [0.5, 'rgba(190,215,250,0.08)'], [1, 'rgba(40,70,130,0.20)']]);
        rr(256, -65, 38, 28, 3); ctx.fill();
        ctx.strokeStyle = 'rgba(190,215,250,0.20)';
        ctx.lineWidth = 1;
        ctx.beginPath(); ctx.moveTo(262, -63); ctx.lineTo(270, -40); ctx.stroke();
        // reticle dot
        ctx.fillStyle = 'rgba(255,80,70,0.95)';
        ctx.beginPath(); ctx.arc(275, -51, 2.1, 0, Math.PI * 2); ctx.fill();

        // handguard
        ctx.fillStyle = lgrad(0, -18, 0, 18, [[0, '#45454F'], [0.28, '#32323A'], [0.62, '#25252B'], [1, '#151518']]);
        rr(102, -17, 106, 34, 5); ctx.fill(); ink(1.8);
        // top rail (handguard)
        ctx.fillStyle = '#222228';
        ctx.fillRect(106, -22, 100, 6);
        ctx.fillStyle = '#3E3E47';
        for (let x = 108; x < 202; x += 8) ctx.fillRect(x, -25, 4, 4);
        ctx.strokeStyle = '#101012';
        ctx.lineWidth = 1.2;
        ctx.strokeRect(106, -22, 100, 6);
        // vents
        ctx.fillStyle = '#111114';
        for (let i = 0; i < 5; i++) {
            rr(116 + i * 17, 1, 11, 8, 3); ctx.fill();
        }
        ctx.strokeStyle = 'rgba(255,255,255,0.10)';
        ctx.lineWidth = 1.4;
        ctx.beginPath(); ctx.moveTo(108, -14); ctx.lineTo(202, -14); ctx.stroke();
        ctx.beginPath(); ctx.moveTo(108, 12); ctx.lineTo(198, 12); ctx.stroke();

        // gas block and front sight
        ctx.fillStyle = lgrad(0, -20, 0, -2, [[0, '#42424B'], [1, '#1C1C20']]);
        rr(86, -22, 20, 16, 3); ctx.fill(); ink(1.4);
        ctx.fillStyle = '#34343C';
        ctx.beginPath(); ctx.moveTo(92, -22); ctx.lineTo(96, -30); ctx.lineTo(100, -22); ctx.closePath(); ctx.fill();

        // barrel and muzzle brake
        ctx.fillStyle = lgrad(0, -6, 0, 6, [[0, '#4F4F59'], [0.35, '#33333A'], [1, '#151518']]);
        ctx.fillRect(0, -6, 106, 12);
        ctx.strokeStyle = '#101012';
        ctx.lineWidth = 1.2;
        ctx.strokeRect(0, -6, 106, 12);
        ctx.fillStyle = 'rgba(255,255,255,0.12)';
        ctx.fillRect(24, -5, 62, 1.6);
        ctx.fillStyle = lgrad(0, -8, 0, 8, [[0, '#4A4A54'], [0.4, '#2A2A30'], [1, '#121215']]);
        rr(0, -8, 24, 16, 3); ctx.fill(); ink(1.4);
        ctx.fillStyle = '#0B0B0D';
        for (const sx of [5, 11, 17]) ctx.fillRect(sx, -4, 3, 8);

        // left support hand
        ctx.fillStyle = lgrad(96, 6, 220, 96, [[0, '#3F3F3E'], [0.55, '#2B2B2A'], [1, '#171716']]);
        ctx.beginPath();
        ctx.moveTo(104, 20);
        ctx.quadraticCurveTo(150, 8, 206, 14);
        ctx.quadraticCurveTo(228, 40, 220, 70);
        ctx.quadraticCurveTo(168, 88, 112, 64);
        ctx.quadraticCurveTo(92, 44, 104, 20);
        ctx.closePath(); ctx.fill(); ink(1.8);
        // sleeve
        ctx.fillStyle = lgrad(140, 70, 150, 250, [[0, '#3A3A36'], [0.5, '#2A2A27'], [1, '#171715']]);
        ctx.beginPath();
        ctx.moveTo(110, 58);
        ctx.lineTo(222, 68);
        ctx.lineTo(272, 240);
        ctx.lineTo(52, 262);
        ctx.closePath(); ctx.fill(); ink(1.8);
        ctx.strokeStyle = 'rgba(0,0,0,0.28)';
        ctx.lineWidth = 3;
        ctx.beginPath(); ctx.moveTo(110, 96); ctx.quadraticCurveTo(160, 118, 226, 100); ctx.stroke();
        ctx.beginPath(); ctx.moveTo(96, 130); ctx.quadraticCurveTo(156, 152, 240, 132); ctx.stroke();
        // fingers over the handguard
        ctx.fillStyle = lgrad(0, -22, 0, 8, [[0, '#4C4C4A'], [0.5, '#353533'], [1, '#1E1E1D']]);
        for (let i = 0; i < 4; i++) {
            const fx = 118 + i * 21;
            rr(fx, -21 + i * 1.5, 15, 30, 6); ctx.fill(); ink(1.5);
            ctx.fillStyle = 'rgba(255,255,255,0.07)';
            rr(fx + 3, -18 + i * 1.5, 9, 8, 3); ctx.fill();
            ctx.fillStyle = lgrad(0, -22, 0, 8, [[0, '#4C4C4A'], [0.5, '#353533'], [1, '#1E1E1D']]);
        }
        // thumb over the side
        ctx.fillStyle = lgrad(190, -6, 220, 24, [[0, '#454543'], [1, '#232322']]);
        rr(192, -8, 32, 14, 6); ctx.fill(); ink(1.5);

        // right hand on the grip
        ctx.fillStyle = lgrad(300, 30, 400, 130, [[0, '#3E3E3C'], [0.6, '#2A2A29'], [1, '#161615']]);
        ctx.beginPath();
        ctx.moveTo(306, 32);
        ctx.quadraticCurveTo(352, 26, 386, 44);
        ctx.quadraticCurveTo(412, 80, 388, 112);
        ctx.quadraticCurveTo(352, 132, 326, 108);
        ctx.quadraticCurveTo(302, 76, 306, 32);
        ctx.closePath(); ctx.fill(); ink(1.8);
        // right sleeve
        ctx.fillStyle = lgrad(360, 100, 380, 280, [[0, '#383834'], [0.5, '#282825'], [1, '#151514']]);
        ctx.beginPath();
        ctx.moveTo(322, 106);
        ctx.lineTo(390, 110);
        ctx.lineTo(500, 292);
        ctx.lineTo(286, 300);
        ctx.closePath(); ctx.fill(); ink(1.8);
        ctx.strokeStyle = 'rgba(0,0,0,0.28)';
        ctx.lineWidth = 3;
        ctx.beginPath(); ctx.moveTo(330, 150); ctx.quadraticCurveTo(390, 162, 446, 146); ctx.stroke();
        ctx.beginPath(); ctx.moveTo(314, 192); ctx.quadraticCurveTo(384, 206, 462, 186); ctx.stroke();
        // fingers around the grip
        ctx.fillStyle = lgrad(0, 36, 0, 100, [[0, '#4A4A48'], [0.5, '#333331'], [1, '#1D1D1C']]);
        for (let i = 0; i < 3; i++) {
            const fy = 44 + i * 20;
            rr(312 + i * 4, fy, 44, 15, 6); ctx.fill(); ink(1.4);
            ctx.fillStyle = 'rgba(255,255,255,0.06)';
            rr(317 + i * 4, fy + 3, 30, 5, 2); ctx.fill();
            ctx.fillStyle = lgrad(0, 36, 0, 100, [[0, '#4A4A48'], [0.5, '#333331'], [1, '#1D1D1C']]);
        }
        // thumb
        ctx.fillStyle = lgrad(298, 34, 330, 68, [[0, '#444442'], [1, '#222221']]);
        rr(296, 36, 28, 15, 6); ctx.fill(); ink(1.4);

        // muzzle flash
        if (r.muzzle > 0) {
            const fa = clamp(r.muzzle / 55, 0, 1);
            ctx.fillStyle = 'rgba(250,204,21,' + (0.85 * fa).toFixed(2) + ')';
            ctx.beginPath();
            ctx.moveTo(1, -11); ctx.lineTo(-48, -4); ctx.lineTo(-22, 0); ctx.lineTo(-54, 8); ctx.lineTo(1, 11); ctx.lineTo(11, 0);
            ctx.closePath(); ctx.fill();
            ctx.fillStyle = 'rgba(255,247,214,' + (0.95 * fa).toFixed(2) + ')';
            ctx.beginPath();
            ctx.moveTo(1, -5); ctx.lineTo(-26, -1); ctx.lineTo(-12, 0); ctx.lineTo(-28, 4); ctx.lineTo(1, 5); ctx.lineTo(6, 0);
            ctx.closePath(); ctx.fill();
        }
        ctx.restore();

        /* ---------- tiny aim crosshair ---------- */
        const ax = bx + r.aimX;
        const ay = by + r.aimY;
        const ch = state.crosshair;
        const xcol = COLORS[ch.color] || COLORS.red;
        const tiny = (stroke, lw, arm, gap) => {
            ctx.strokeStyle = stroke;
            ctx.lineWidth = lw;
            ctx.lineCap = 'butt';
            ctx.beginPath();
            ctx.moveTo(ax - gap - arm, ay); ctx.lineTo(ax - gap, ay);
            ctx.moveTo(ax + gap, ay); ctx.lineTo(ax + gap + arm, ay);
            ctx.moveTo(ax, ay - gap - arm); ctx.lineTo(ax, ay - gap);
            ctx.moveTo(ax, ay + gap); ctx.lineTo(ax, ay + gap + arm);
            ctx.stroke();
        };
        if (ch.enabled && !(ch.hideOnAds && r.rightHeld)) {
            tiny('rgba(0,0,0,0.85)', 3.2, 6.5, 2.6);
            tiny(xcol, 1.3, 6.5, 2.6);
            ctx.fillStyle = 'rgba(0,0,0,0.85)';
            ctx.beginPath(); ctx.arc(ax, ay, 2.0, 0, Math.PI * 2); ctx.fill();
            ctx.fillStyle = xcol;
            ctx.beginPath(); ctx.arc(ax, ay, 1.1, 0, Math.PI * 2); ctx.fill();
        }
    }

    if (rangeCanvas) {
        rangeCanvas.addEventListener('contextmenu', (e) => e.preventDefault());
        rangeCanvas.addEventListener('pointerdown', (e) => {
            if (e.button === 0) {
                state.range.leftHeld = true;
                if (document.pointerLockElement !== rangeCanvas && rangeCanvas.requestPointerLock) {
                    try {
                        const p = rangeCanvas.requestPointerLock();
                        if (p && p.catch) p.catch(() => { /* mouse lock not needed */ });
                    } catch (err) { /* ignore */ }
                }
            } else if (e.button === 2) {
                state.range.rightHeld = true;
            }
        });
        rangeCanvas.addEventListener('pointermove', (e) => {
            const dx = e.movementX || 0;
            const dy = e.movementY || 0;
            state.range.aimX = clamp(state.range.aimX + dx * 0.55, RANGE.minX, RANGE.maxX);
            state.range.aimY = clamp(state.range.aimY + dy * 0.55, RANGE.minY, RANGE.maxY);
        });
        rangeCanvas.addEventListener('pointerleave', () => {
            if (document.pointerLockElement !== rangeCanvas) {
                state.range.leftHeld = false;
                state.range.rightHeld = false;
            }
        });
    }

    window.addEventListener('pointerup', (e) => {
        if (e.button === 0) state.range.leftHeld = false;
        if (e.button === 2) state.range.rightHeld = false;
    });
    window.addEventListener('blur', () => {
        state.range.leftHeld = false;
        state.range.rightHeld = false;
    });
    document.addEventListener('pointerlockchange', () => {
        if (document.pointerLockElement !== rangeCanvas) {
            state.range.leftHeld = false;
            state.range.rightHeld = false;
        }
    });

    function tick(now) {
        const dt = Math.min(100, now - recoil.last);
        recoil.last = now;

        if (state.engine) {
            // Slow the simulation by 8x so the pull path is easy to see
            const interval = Math.max(12, state.delay * 8);
            recoil.timer += dt;
            let guard = 0;
            while (recoil.timer >= interval && guard < 6) {
                recoil.timer -= interval;
                guard++;
                const last = recoil.path[recoil.path.length - 1] || { x: 0, y: 0 };
                recoil.path.push({
                    x: last.x + state.horizontal * 2.0,
                    y: last.y + Math.max(0.3, state.vertical) * 2.0
                });
                if (recoil.path.length > 160) recoil.path.shift();
            }
        } else if (recoil.path.length) {
            recoil.path = [];
            recoil.timer = 0;
        }

        for (const c of canvases) drawPreview(c, now);
        updateRange(dt, now);
        drawRange(now);
        requestAnimationFrame(tick);
    }

    /* ============ INIT ============ */
    syncRecoilInputs();
    syncSwitches();
    renderPresets();
    syncEngine();
    updateCalib();
    setFooterText(DEFAULT_FOOTER);
    loadVersionJson();
    loadRelease();
    requestAnimationFrame(tick);
})();
