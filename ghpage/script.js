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
            const tag = rel.tag_name || 'v1.1.0';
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
        activePreset: 'M762'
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

    /* ============ SLIDERS AND FIELDS ============ */
    function bindRange(id, outKey, apply, format) {
        const input = $('#' + id);
        if (!input) return;
        const out = $(`[data-out="${outKey}"]`);
        const show = () => {
            apply(parseFloat(input.value));
            if (out) out.textContent = format ? format(parseFloat(input.value)) : input.value;
        };
        input.addEventListener('input', show);
    }

    const f2 = (v) => v.toFixed(2);
    const f0 = (v) => String(Math.round(v));

    bindRange('sVertical', 'vertical', (v) => { state.vertical = v; updateCalib(); }, f2);
    bindRange('sHorizontal', 'horizontal', (v) => { state.horizontal = v; }, f2);
    bindRange('sDelay', 'delay', (v) => { state.delay = v; }, f0);

    bindRange('cSize', 'cSize', (v) => { state.crosshair.size = v; }, f0);
    bindRange('cStroke', 'cStroke', (v) => { state.crosshair.stroke = v; }, f0);
    bindRange('cGap', 'cGap', (v) => { state.crosshair.gap = v; }, f0);
    bindRange('cOpacity', 'cOpacity', (v) => { state.crosshair.opacity = v; }, f0);
    bindRange('cFovSize', 'cFovSize', (v) => { state.crosshair.fovSize = v; }, f0);

    bindRange('calCrouch', 'calCrouch', (v) => { state.calib.crouch = v; updateCalib(); }, f2);
    bindRange('calStep', 'calStep', (v) => { state.calib.step = v; updateCalib(); }, f2);
    bindRange('calGlobal', 'calGlobal', (v) => { state.calib.global = v; updateCalib(); }, f2);

    bindRange('stSize', 'stSize', (v) => { state.stats.size = v; }, f0);
    bindRange('stX', 'stX', (v) => { state.stats.x = v; }, f0);
    bindRange('stY', 'stY', (v) => { state.stats.y = v; }, f0);

    bindRange('setOpacity', 'setOpacity', (v) => {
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

    function syncControl(id, value, outKey, format) {
        const input = $('#' + id);
        if (!input) return;
        input.value = String(value);
        const out = $(`[data-out="${outKey}"]`);
        if (out) out.textContent = format ? format(parseFloat(input.value)) : input.value;
    }

    function syncRecoilInputs() {
        syncControl('sVertical', state.vertical, 'vertical', f2);
        syncControl('sHorizontal', state.horizontal, 'horizontal', f2);
        syncControl('sDelay', state.delay, 'delay', f0);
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
    }

    if (engineBtn) {
        engineBtn.addEventListener('click', () => {
            state.engine = !state.engine;
            recoil.path = [];
            recoil.timer = 0;
            syncEngine();
            toast(state.engine ? 'Engine on' : 'Engine off');
        });
    }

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
