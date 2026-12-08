/* Hashtag Search – Vorschläge beim Tippen von #Begriffen und Raster-Ansicht der Treffer in der Jellyfin-Suche. */
(function () {
    'use strict';
    if (window.__hashtagSearchLoaded) { return; }
    window.__hashtagSearchLoaded = true;

    var data = window.__hashtagSearchData || { terms: [], special: [] };
    var libraryTerms = null;
    var loadingLibrary = false;
    var box = null;
    var activeInput = null;
    var entries = [];
    var selected = -1;

    function norm(s) {
        return String(s || '').toLowerCase()
            .replace(/ä/g, 'ae').replace(/ö/g, 'oe').replace(/ü/g, 'ue').replace(/ß/g, 'ss')
            .replace(/[^a-z0-9]/g, '');
    }

    function apiClient() {
        return window.ApiClient || window.apiClient || null;
    }

    function loadLibraryTerms() {
        if (libraryTerms || loadingLibrary) { return; }
        var api = apiClient();
        if (!api || typeof api.getCurrentUserId !== 'function') { return; }
        loadingLibrary = true;
        var url = api.getUrl('Items/Filters', {
            UserId: api.getCurrentUserId(),
            IncludeItemTypes: 'Movie,Series',
            Recursive: true
        });
        api.getJSON(url).then(function (r) {
            libraryTerms = [].concat((r && r.Genres) || [], (r && r.Tags) || []);
            if (activeInput) { update(activeInput); }
        }, function () {
            libraryTerms = [];
        });
    }

    // Alle Vorschläge: Genres/Tags aus der Bibliothek, Synonyme, Spezialfilter – ohne Doppelte.
    function allTerms() {
        var seen = {};
        var list = [];
        function add(t, kind) {
            var k = norm(t);
            if (!k || seen[k]) { return; }
            seen[k] = true;
            list.push({ text: t, key: k, kind: kind });
        }
        (libraryTerms || []).forEach(function (t) { add(t, 'Bibliothek'); });
        (data.terms || []).forEach(function (t) { add(t, 'Begriff'); });
        (data.special || []).forEach(function (t) { add(t, 'Filter'); });
        return list;
    }

    // Den Baustein direkt vor dem Cursor finden: "#act", "##kom", "-#hor", "#action|#thr".
    function currentToken(input) {
        var pos = input.selectionStart == null ? input.value.length : input.selectionStart;
        var before = input.value.slice(0, pos);
        var m = /(-?)(#{1,2})([^#|]*)$/.exec(before);
        if (!m) { return null; }
        // Nur am Anfang, nach Leerzeichen oder nach "|".
        var startIdx = m.index;
        if (startIdx > 0 && !/[\s|]/.test(before.charAt(startIdx - 1))) { return null; }
        return { start: startIdx + m[1].length + m[2].length, end: pos, partial: m[3] };
    }

    function ensureBox() {
        if (box) { return box; }
        box = document.createElement('div');
        box.id = 'hashtagsearch-suggest-box';
        box.style.cssText = 'position:fixed;z-index:100000;display:none;max-height:320px;overflow-y:auto;' +
            'background:#202020;border:1px solid #444;border-radius:6px;box-shadow:0 6px 18px rgba(0,0,0,.6);' +
            'font-size:0.95em;min-width:220px;';
        box.addEventListener('mousedown', function (e) {
            var row = e.target.closest('[data-idx]');
            if (!row) { return; }
            e.preventDefault();
            accept(parseInt(row.getAttribute('data-idx'), 10));
        });
        document.body.appendChild(box);
        return box;
    }

    function hide() {
        if (box) { box.style.display = 'none'; }
        entries = [];
        selected = -1;
    }

    function render(input) {
        var b = ensureBox();
        if (!entries.length) { hide(); return; }
        var r = input.getBoundingClientRect();
        b.style.left = r.left + 'px';
        b.style.top = (r.bottom + 4) + 'px';
        b.style.width = Math.max(220, Math.min(r.width, 420)) + 'px';
        b.innerHTML = '';
        entries.forEach(function (e, i) {
            var row = document.createElement('div');
            row.setAttribute('data-idx', String(i));
            row.style.cssText = 'padding:7px 12px;cursor:pointer;display:flex;justify-content:space-between;gap:12px;' +
                (i === selected ? 'background:#00a4dc;color:#fff;' : 'color:#ddd;');
            var name = document.createElement('span');
            name.textContent = e.prefix + e.text;
            var kind = document.createElement('span');
            kind.textContent = e.kind;
            kind.style.cssText = 'opacity:.6;font-size:.85em;';
            row.appendChild(name);
            row.appendChild(kind);
            b.appendChild(row);
        });
        b.style.display = 'block';
    }

    function update(input) {
        var tok = currentToken(input);
        if (!tok) { hide(); return; }
        loadLibraryTerms();
        var p = norm(tok.partial);
        var hashes = input.value.slice(0, tok.start).match(/#+$/);
        var prefix = hashes ? hashes[0] : '#';
        var list = allTerms();
        var starts = [];
        var contains = [];
        list.forEach(function (t) {
            if (!p || t.key.indexOf(p) === 0) { starts.push(t); } else if (t.key.indexOf(p) > 0) { contains.push(t); }
        });
        starts.sort(function (a, b) { return a.text.localeCompare(b.text, 'de'); });
        entries = starts.concat(contains).slice(0, 12).map(function (t) {
            return { text: t.text, kind: t.kind, prefix: prefix };
        });
        // Nichts zu ergänzen, wenn schon exakt eingetippt.
        if (entries.length === 1 && norm(entries[0].text) === p) { entries = []; }
        selected = entries.length ? 0 : -1;
        render(input);
    }

    function accept(idx) {
        var input = activeInput;
        if (!input || idx < 0 || idx >= entries.length) { return; }
        var tok = currentToken(input);
        if (!tok) { hide(); return; }
        var value = input.value;
        var insert = entries[idx].text + ' ';
        input.value = value.slice(0, tok.start) + insert + value.slice(tok.end).replace(/^\s+/, '');
        var caret = tok.start + insert.length;
        try { input.setSelectionRange(caret, caret); } catch (e) { /* ignorieren */ }
        hide();
        input.dispatchEvent(new Event('input', { bubbles: true }));
        input.focus();
    }

    function isSearchInput(el) {
        return el && el.tagName === 'INPUT' &&
            (el.type === 'search' || /search/i.test(el.className || '') || /search/i.test(el.id || ''));
    }

    document.addEventListener('input', function (e) {
        if (!isSearchInput(e.target)) { return; }
        updateGrid();
        if (data.suggest === false) { return; }
        activeInput = e.target;
        update(e.target);
    }, true);

    document.addEventListener('keydown', function (e) {
        if (!box || box.style.display === 'none' || e.target !== activeInput) { return; }
        if (e.key === 'ArrowDown') {
            selected = (selected + 1) % entries.length; render(activeInput); e.preventDefault(); e.stopPropagation();
        } else if (e.key === 'ArrowUp') {
            selected = (selected - 1 + entries.length) % entries.length; render(activeInput); e.preventDefault(); e.stopPropagation();
        } else if (e.key === 'Tab' || (e.key === 'Enter' && selected >= 0)) {
            accept(selected); e.preventDefault(); e.stopPropagation();
        } else if (e.key === 'Escape') {
            hide(); e.preventDefault(); e.stopPropagation();
        }
    }, true);

    document.addEventListener('focusout', function (e) {
        if (e.target === activeInput) { setTimeout(hide, 150); }
    }, true);

    window.addEventListener('hashchange', function () { hide(); updateGrid(); });
    window.addEventListener('resize', function () { if (activeInput && entries.length) { render(activeInput); } });

    // ---------- Raster-Ansicht: Cover 10 nebeneinander, dann nach unten, ohne Begrenzung ----------

    var GRID_CLASS = 'hashtagsearch-grid';

    function injectGridCss() {
        if (document.getElementById('hashtagsearch-grid-css')) { return; }
        var cols = parseInt(data.columns, 10) || 10;
        var css =
            '#searchPage.' + GRID_CLASS + ' .searchResults .emby-scroller{overflow:visible!important;padding-left:3.3%;padding-right:3.3%;}' +
            '#searchPage.' + GRID_CLASS + ' .searchResults .emby-scrollbuttons{display:none!important;}' +
            '#searchPage.' + GRID_CLASS + ' .searchResults .itemsContainer.scrollSlider{' +
                'display:grid!important;grid-template-columns:repeat(' + cols + ',minmax(0,1fr));' +
                'column-gap:1em;row-gap:1.4em;transform:none!important;width:auto!important;white-space:normal!important;}' +
            '#searchPage.' + GRID_CLASS + ' .searchResults .itemsContainer.scrollSlider>.card{' +
                'width:auto!important;max-width:none!important;min-width:0!important;margin:0!important;display:block!important;}' +
            '#searchPage.' + GRID_CLASS + ' .searchResults .itemsContainer.scrollSlider>.card .cardBox{margin:0!important;}' +
            '@media (max-width:1100px){#searchPage.' + GRID_CLASS + ' .searchResults .itemsContainer.scrollSlider{grid-template-columns:repeat(' + Math.min(cols, 6) + ',minmax(0,1fr));}}' +
            '@media (max-width:700px){#searchPage.' + GRID_CLASS + ' .searchResults .itemsContainer.scrollSlider{grid-template-columns:repeat(' + Math.min(cols, 3) + ',minmax(0,1fr));}}';
        var style = document.createElement('style');
        style.id = 'hashtagsearch-grid-css';
        style.textContent = css;
        document.head.appendChild(style);
    }

    function currentQuery() {
        var input = document.querySelector('#searchPage #searchTextInput, #searchPage input.searchfields-txtSearch');
        if (input && input.value) { return input.value; }
        var m = /[?&]query=([^&]*)/.exec(window.location.hash || '');
        if (!m) { return ''; }
        try { return decodeURIComponent(m[1].replace(/\+/g, ' ')); } catch (e) { return ''; }
    }

    function updateGrid() {
        if (data.grid === false) { return; }
        var page = document.getElementById('searchPage');
        if (!page) { return; }
        var on = /^\s*-?#/.test(currentQuery());
        if (on) { injectGridCss(); }
        if (page.classList.contains(GRID_CLASS) !== on) { page.classList.toggle(GRID_CLASS, on); }
    }

    // Jellyfin baut die Seiten ohne Neuladen um – leicht und regelmäßig nachsehen.
    setInterval(updateGrid, 400);
    document.addEventListener('viewshow', updateGrid, true);
})();
