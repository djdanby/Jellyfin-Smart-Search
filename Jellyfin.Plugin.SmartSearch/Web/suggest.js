/* Jellyfin Smart Search – Vorschläge beim Tippen von #Begriffen und Raster-Ansicht der Treffer in der Jellyfin-Suche. */
(function () {
    'use strict';
    if (window.__smartSearchLoaded) { return; }
    window.__smartSearchLoaded = true;

    var data = window.__smartSearchData || { terms: [], special: [] };

    // ---------- Sprache ----------
    var I18N = window.__hsI18n || {};
    var LANG = I18N[data.lang] ? data.lang : 'de';
    var TX = I18N[LANG] || {};
    var TXDE = I18N.de || {};
    function t(key, vars) {
        var s = TX[key] != null ? TX[key] : (TXDE[key] != null ? TXDE[key] : key);
        if (vars) { Object.keys(vars).forEach(function (k) { s = s.split('{' + k + '}').join(vars[k]); }); }
        return s;
    }
    // Filter-Schlüsselwörter: deutsch oder englisch (der Server versteht beide).
    var FK = LANG === 'de'
        ? { seen: 'Gesehen', unseen: 'Ungesehen', fav: 'Favorit', neu: 'Neu', dec: 'er', stars: 'Sterne' }
        : { seen: 'Watched', unseen: 'Unwatched', fav: 'Favorite', neu: 'New', dec: 's', stars: 'Stars' };
    var SPECIAL = ['FSK0', 'FSK6', 'FSK12', 'FSK16', 'FSK18', '4K', 'FullHD', 'HD', 'SD', FK.seen, FK.unseen, FK.fav, FK.neu]
        .concat(['70', '80', '90', '2000', '2010', '2020'].map(function (d) { return d + FK.dec; }))
        .concat([FK.stars + '>7', FK.stars + '<5']);
    var libraryTerms = null;
    var loadingLibrary = false;
    // Begriffe der Bibliothek erst laden, wenn sie wirklich gebraucht werden (# getippt oder Hilfe geöffnet).
    // Vorher bremste schon der Klick ins Suchfeld die normale Jellyfin-Suche aus.
    var termsWanted = false;
    var box = null;
    var activeInput = null;
    var entries = [];
    var selected = -1;

    function norm(s) {
        return String(s || '').toLowerCase()
            .replace(/ä/g, 'ae').replace(/ö/g, 'oe').replace(/ü/g, 'ue').replace(/ß/g, 'ss')
            .replace(/[^a-z0-9]/g, '');
    }

    // Jellyfin 12.4 verwaltet das Suchfeld selbst (React) – Wert über den nativen Setter setzen,
    // sonst überschreibt Jellyfin ihn wieder und es wird nicht gesucht.
    var nativeValueSetter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set;

    function setInputValue(input, value, quiet) {
        nativeValueSetter.call(input, value);
        suppressSuggest = !!quiet;
        try { input.dispatchEvent(new Event('input', { bubbles: true })); } finally { suppressSuggest = false; }
    }

    function apiClient() {
        return window.ApiClient || window.apiClient || null;
    }

    function names(list) {
        return (list || []).map(function (x) { return typeof x === 'string' ? x : (x && x.Name); }).filter(Boolean);
    }

    // ---------- Admins/Moderatoren: Format- und Auflösungssuche ----------
    var PRIV = null; // null = noch unbekannt
    var RES = ['<480', '<720', '>=1080', '>=2160'];
    function privTerms() {
        var f = data.formats || {};
        return [].concat(f.container || [], f.video || [], f.audio || [], RES);
    }
    function withPriv(cb) {
        if (PRIV !== null) { cb(PRIV); return; }
        var api = apiClient();
        if (!api || typeof api.getCurrentUserId !== 'function') { cb(false); return; }
        var id = String(api.getCurrentUserId() || '').replace(/-/g, '').toLowerCase();
        if ((data.mods || []).indexOf(id) >= 0) { PRIV = true; cb(true); return; }
        api.getCurrentUser().then(function (u) {
            PRIV = !!(u && u.Policy && u.Policy.IsAdministrator);
            cb(PRIV);
        }, function () { cb(false); });
    }

    function loadLibraryTerms() {
        withPriv(function () { /* vorab klären, damit Vorschläge passen */ });
        if (!termsWanted || libraryTerms || loadingLibrary) { return; }
        var api = apiClient();
        if (!api || typeof api.getCurrentUserId !== 'function') { return; }
        loadingLibrary = true;
        // Dieselbe (vom Server gemerkte) Liste wie für die Rangfolge – nur eine Abfrage.
        loadTermsByType().then(function (tt) {
            var seen = {};
            libraryTerms = [];
            if (tt) {
                [tt.movies, tt.series].forEach(function (d) {
                    (d.genres || []).concat(d.tags || []).forEach(function (x) {
                        if (x && x.name && !seen[x.name]) { seen[x.name] = 1; libraryTerms.push(x.name); }
                    });
                });
            }
            if (activeInput && document.activeElement === activeInput) { update(activeInput); }
        });
    }

    // Genres und Tags der Bibliothek nach Wichtigkeit: Genres (häufigste zuerst), dann Tags (häufigste zuerst).
    // Solange die Zahlen noch laden: null (dann alphabetisch wie bisher) – die Liste baut sich danach neu auf.
    var rankedLoading = false;
    function rankedLibrary(series) {
        if (!termsByType) {
            if (termsWanted && !rankedLoading) {
                rankedLoading = true;
                loadTermsByType().then(function () {
                    if (activeInput && document.activeElement === activeInput) { update(activeInput); }
                });
            }
            return null;
        }
        var d = series ? termsByType.series : termsByType.movies;
        var other = series ? termsByType.movies : termsByType.series;
        function names(a, b) {
            var seen = {};
            return a.concat(b).filter(function (x) { var k = norm(x.name); if (seen[k]) { return false; } seen[k] = 1; return true; })
                .map(function (x) { return x.name; });
        }
        return { genres: names(d.genres, other.genres), tags: names(d.tags, other.tags) };
    }

    // Rang je Begriff für die Sortierung beim Tippen (kleiner = weiter oben).
    function termRanks(series) {
        var r = {};
        var i = 0;
        var ranked = rankedLibrary(series);
        function put(x) { var k = norm(x); if (k && r[k] === undefined) { r[k] = i++; } }
        if (ranked) { ranked.genres.forEach(put); }
        (data.links || []).forEach(put);
        SPECIAL.forEach(put);
        (data.terms || []).forEach(put);
        if (ranked) { ranked.tags.forEach(put); }
        return r;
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
        // Gleiche Reihenfolge und Beschriftung wie beim Aufklappen: Genres, eigene Tags, Filter, Begriffe, Tags.
        var ranked = rankedLibrary(false);
        if (ranked) { ranked.genres.forEach(function (x) { add(x, t('kgenre')); }); }
        (data.links || []).forEach(function (x) { add(x, t('own')); });
        SPECIAL.forEach(function (x) { add(x, t('filter')); });
        (data.terms || []).forEach(function (x) { add(x, t('termk')); });
        if (ranked) { ranked.tags.forEach(function (x) { add(x, t('ktag')); }); }
        (libraryTerms || []).forEach(function (x) { add(x, t('lib')); });
        if (PRIV) { privTerms().forEach(function (x) { add(x, t('adm_k')); }); }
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
        box.id = 'smartsearch-suggest-box';
        box.style.cssText = 'position:fixed;z-index:2147483647;display:none;max-height:320px;overflow-y:auto;' +
            'background:#202020;border:1px solid #444;border-radius:6px;box-shadow:0 6px 18px rgba(0,0,0,.6);' +
            'font-size:0.95em;min-width:220px;';
        box.addEventListener('mousedown', function (e) {
            // Suchfeld behält immer den Fokus – auch bei Klick auf die Kopfzeile oder die Bildlaufleiste.
            e.preventDefault();
            if (e.target.closest('[data-hs-help]')) {
                hide();
                if (activeInput) { activeInput.blur(); }
                withPriv(function () { openHelp(); });
                return;
            }
            var row = e.target.closest('[data-idx]');
            if (!row) { return; }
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

    var browseMode = false;
    // Nur "#" oder "##" getippt: Kurzhilfe oben in der Liste weiter zeigen.
    var headHint = false;
    // Nach dem Übernehmen eines Vorschlags die Liste nicht sofort wieder aufklappen.
    var suppressSuggest = false;

    function render(input) {
        var b = ensureBox();
        if (!entries.length) { hide(); return; }
        // Fremde Suchleisten (z. B. Ratings-Plugin) haben ein eigenes Ergebnisfenster auf der höchsten Ebene:
        // unsere Liste kommt darüber (gleiche Ebene, aber später im Dokument) und dessen Fenster wird solange ausgeblendet.
        if (document.body.lastElementChild !== b) { document.body.appendChild(b); }
        if (input.closest && FOREIGN_SEARCH_FIELDS.some(function (sel) { return input.closest(sel); })) { hideForeignDropdowns(); }
        var r = input.getBoundingClientRect();
        b.style.left = r.left + 'px';
        b.style.top = (r.bottom + 4) + 'px';
        b.style.width = Math.max(260, Math.min(r.width, 440)) + 'px';
        b.style.maxHeight = (browseMode || headHint) ? '380px' : '320px';
        b.innerHTML = '';
        var helpBtn = data.help === false ? '' :
            '<span data-hs-help="1" title="' + esc(t('btn_t')) + '" style="float:right;margin:0 0 4px 10px;width:22px;height:22px;line-height:20px;' +
            'text-align:center;border:1px solid rgba(255,255,255,.4);border-radius:50%;cursor:pointer;font-weight:bold;color:#ddd;font-size:12px;">?</span>';
        // Kopfzeile mit Kurzhilfe: bei leerem Feld und direkt nach "#" bzw. "##" (noch kein Buchstabe getippt).
        var showHead = browseMode || headHint;
        if (!showHead && helpBtn) {
            var bar = document.createElement('div');
            bar.style.cssText = 'padding:5px 10px 5px 12px;font-size:.8em;color:#999;border-bottom:1px solid #333;line-height:22px;overflow:hidden;';
            bar.innerHTML = helpBtn + esc(t('help_open'));
            b.appendChild(bar);
        }
        if (showHead) {
            var head = document.createElement('div');
            head.style.cssText = 'padding:8px 12px;font-size:.85em;color:#aaa;border-bottom:1px solid #333;line-height:1.5;';
            head.innerHTML = helpBtn + '<b style="color:#ddd">#' + esc(t('word')) + '</b> = ' + esc(t('movies')) + ' &nbsp;·&nbsp; <b style="color:#ddd">##' + esc(t('word')) + '</b> = ' + esc(t('series')) + '<br>' +
                esc(t('combine')) + ': <code>#Action #' + esc(t('comedy')) + '</code>, ' + esc(t('without')) + ': <code>-#Horror</code>' +
                (data.semantic === true ? '<br><code>' + esc(t('sem_example')) + '</code> = ' + esc(t('ex_sem')) : '') +
                ' &nbsp;·&nbsp; ' + esc(t('more')) + ' <b style="color:#00a4dc">?</b>';
            b.appendChild(head);
        }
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

    // Leeres Feld (oder "#Action " mit Leerzeichen am Ende): alle Begriffe zum Durchblättern anbieten.
    function browse(input) {
        var value = input.value;
        var empty = value.trim() === '';
        var appendable = /^\s*-?#/.test(value) && /\s$/.test(value);
        if (!empty && !appendable) { hide(); return; }
        if (appendable) { termsWanted = true; }
        loadLibraryTerms();
        var prefix = /^\s*-?##/.test(value) ? '##' : '#';
        var seen = {};
        var list = [];
        function add(x, kind, key) { var k = key || norm(x); if (k && !seen[k]) { seen[k] = 1; list.push({ text: x, kind: kind }); } }
        // Reihenfolge: zuerst Sinnvolles (Genres nach Häufigkeit, eigene Tags, Filter),
        // danach die übrigen Tags aus den Metadaten – die häufigsten zuerst.
        var ranked = rankedLibrary(prefix === '##');
        if (ranked) {
            ranked.genres.forEach(function (x) { add(x, t('kgenre')); });
            (data.links || []).forEach(function (x) { add(x, t('own')); });
            SPECIAL.forEach(function (x) { add(x, t('filter')); });
            ranked.tags.forEach(function (x) { add(x, t('ktag')); });
        } else {
            (data.links || []).forEach(function (x) { add(x, t('own')); });
            SPECIAL.forEach(function (x) { add(x, t('filter')); });
            (libraryTerms || []).slice().sort(function (a, b) { return a.localeCompare(b, LANG); }).forEach(function (x) { add(x, t('gt')); });
        }
        if (PRIV) { privTerms().forEach(function (x) { add(x, t('adm_k'), norm(x) + '~'); }); }
        browseMode = true;
        entries = list.slice(0, 200).map(function (t) { return { text: t.text, kind: t.kind, prefix: prefix, append: true }; });
        selected = -1; // Enter soll weiter normal suchen
        render(input);
    }

    function update(input) {
        // "#Action " (Leerzeichen am Ende): wieder alle Begriffe zum Dazuklicken anbieten.
        var caretPos = input.selectionStart == null ? input.value.length : input.selectionStart;
        if (caretPos === input.value.length && /\s$/.test(input.value)) { browse(input); return; }
        var tok = currentToken(input);
        if (!tok) { browse(input); return; }
        browseMode = false;
        termsWanted = true;
        loadLibraryTerms();
        var p = norm(tok.partial);
        headHint = !p && /^\s*-?#{1,2}$/.test(input.value.slice(0, tok.end));
        var hashes = input.value.slice(0, tok.start).match(/#+$/);
        var prefix = hashes ? hashes[0] : '#';
        var list = allTerms();
        var starts = [];
        var contains = [];
        list.forEach(function (t) {
            if (!p || t.key.indexOf(p) === 0) { starts.push(t); } else if (t.key.indexOf(p) > 0) { contains.push(t); }
        });
        var rank = termRanks(prefix === '##');
        function score(x) { var r = rank[x.key]; return r === undefined ? 1e6 : r; }
        starts.sort(function (a, b) { return score(a) - score(b) || a.text.localeCompare(b.text, LANG); });
        contains.sort(function (a, b) { return score(a) - score(b); });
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
        // Eintrag merken, bevor hide() die Liste leert.
        var entry = entries[idx];
        if (entry.append) {
            var base = input.value.trim() === '' ? '' : input.value;
            hide();
            setInputValue(input, base + entry.prefix + entry.text + ' ', true);
            try { input.setSelectionRange(input.value.length, input.value.length); } catch (e2) { /* ignorieren */ }
            input.focus();
            return;
        }
        var tok = currentToken(input);
        if (!tok) { hide(); return; }
        var value = input.value;
        var insert = entry.text + ' ';
        hide();
        setInputValue(input, value.slice(0, tok.start) + insert + value.slice(tok.end).replace(/^\s+/, ''), true);
        var caret = tok.start + insert.length;
        try { input.setSelectionRange(caret, caret); } catch (e) { /* ignorieren */ }
        input.focus();
    }

    function isSearchInput(el) {
        return el && el.tagName === 'INPUT' &&
            (el.type === 'search' || /search/i.test(el.className || '') || /search/i.test(el.id || ''));
    }

    document.addEventListener('input', function (e) {
        if (!isSearchInput(e.target)) { return; }
        updateGrid();
        // Vorschläge nur, wenn jemand selbst im Feld tippt (nicht beim Klick auf einen Tag in der Hilfe).
        if (data.suggest === false || suppressSuggest || document.activeElement !== e.target) { return; }
        activeInput = e.target;
        update(e.target);
    }, true);

    document.addEventListener('keydown', function (e) {
        if (!box || box.style.display === 'none' || e.target !== activeInput) { return; }
        if (e.key === 'ArrowDown') {
            selected = (selected + 1) % entries.length; render(activeInput); e.preventDefault(); e.stopPropagation();
        } else if (e.key === 'ArrowUp') {
            selected = (selected - 1 + entries.length) % entries.length; render(activeInput); e.preventDefault(); e.stopPropagation();
        } else if ((e.key === 'Tab' || e.key === 'Enter') && selected >= 0) {
            accept(selected); e.preventDefault(); e.stopPropagation();
        } else if (e.key === 'Escape') {
            hide(); e.preventDefault(); e.stopPropagation();
        }
    }, true);

    var closedOutsideAt = 0;
    document.addEventListener('focusin', function (e) {
        if (!isSearchInput(e.target) || data.suggest === false) { return; }
        if (closedOutsideAt && Date.now() - closedOutsideAt < 1500) { return; }
        activeInput = e.target;
        withPriv(function () { /* vorab klären, damit Vorschläge passen */ });
        setTimeout(function () { if (document.activeElement === e.target) { update(e.target); } }, 50);
    }, true);

    document.addEventListener('mousedown', function (e) {
        // Klick ins Freie (außerhalb von Liste und Suchfeld) schließt die Liste – auch wenn eine fremde
        // Suchleiste (z. B. Ratings-Plugin) den Fokus festhält.
        if (box && !box.contains(e.target) && e.target !== activeInput) {
            if (box.style.display !== 'none') { hide(); }
            // Holt sich die fremde Suchleiste danach den Fokus zurück, die Liste nicht von selbst wieder öffnen.
            closedOutsideAt = Date.now();
        }
        if (isSearchInput(e.target)) { closedOutsideAt = 0; }
        if (isSearchInput(e.target) && document.activeElement === e.target && data.suggest !== false) {
            activeInput = e.target;
            setTimeout(function () { update(e.target); }, 0);
        }
    }, true);

    document.addEventListener('focusout', function (e) {
        if (e.target === activeInput) { setTimeout(hide, 150); }
    }, true);

    window.addEventListener('hashchange', function () { hide(); closeHelp(); updateGrid(); });
    window.addEventListener('resize', function () { if (activeInput && entries.length) { render(activeInput); } });

    // ---------- Raster-Ansicht: Cover 10 nebeneinander, dann nach unten, ohne Begrenzung ----------

    var GRID_CLASS = 'smartsearch-grid';

    function injectGridCss() {
        if (document.getElementById('smartsearch-grid-css')) { return; }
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
        style.id = 'smartsearch-grid-css';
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
        var on = /^\s*-?#/.test(currentQuery()) || (data.semantic === true && /^\s*\?/.test(currentQuery()));
        if (on) { injectGridCss(); }
        if (page.classList.contains(GRID_CLASS) !== on) { page.classList.toggle(GRID_CLASS, on); }
    }


    // ---------- Hilfe-Button (?) neben dem Suchfeld: Schreibweise, Filter, alle Tags ----------

    var termsByType = null;

    // Genres und Tags mit Anzahl pro Typ (häufigste zuerst).
    // Zuerst die kleine, vom Server gemerkte Liste (SmartSearch/Terms); nur wenn das nicht geht,
    // wie früher alle Filme und Serien laden und selbst zählen.
    var termsPromise = null;
    function loadTermsByType() {
        termsWanted = true;
        var api = apiClient();
        if (!api || typeof api.getCurrentUserId !== 'function') { return Promise.resolve(null); }
        if (termsByType) { return Promise.resolve(termsByType); }
        if (termsPromise) { return termsPromise; }
        function clean(d) {
            return { genres: (d && d.genres) || [], tags: (d && d.tags) || [] };
        }
        function load(type) {
            return api.getItems(api.getCurrentUserId(), {
                IncludeItemTypes: type,
                Recursive: true,
                Fields: 'Genres,Tags',
                EnableImages: false,
                EnableUserData: false
            }).then(function (r) {
                var genres = {};
                var tags = {};
                ((r && r.Items) || []).forEach(function (item) {
                    (item.Genres || []).forEach(function (g) { genres[g] = (genres[g] || 0) + 1; });
                    (item.Tags || []).forEach(function (t) { tags[t] = (tags[t] || 0) + 1; });
                });
                function sorted(map) {
                    return Object.keys(map).map(function (k) { return { name: k, count: map[k] }; })
                        .sort(function (a, b) { return b.count - a.count || a.name.localeCompare(b.name, LANG); });
                }
                return { genres: sorted(genres), tags: sorted(tags) };
            }, function () { return { genres: [], tags: [] }; });
        }
        termsPromise = api.getJSON(api.getUrl('SmartSearch/Terms')).then(function (r) {
            if (!r || !r.movies || !r.series) { throw new Error('leer'); }
            return { movies: clean(r.movies), series: clean(r.series) };
        }).catch(function () {
            return Promise.all([load('Movie'), load('Series')]).then(function (res) {
                return { movies: res[0], series: res[1] };
            });
        }).then(function (tt) {
            termsByType = tt;
            return tt;
        });
        return termsPromise;
    }

    function esc(t) {
        return String(t).replace(/[&<>"']/g, function (c) {
            return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c];
        });
    }

    function chip(query, label, count) {
        return '<button type="button" class="hs-chip" data-q="' + esc(query) + '">' + esc(label) +
            (count ? ' <span class="hs-count">' + count + '</span>' : '') + '</button>';
    }

    function ex(query, text) {
        return '<tr><td><button type="button" class="hs-ex" data-q="' + esc(query) + '">' + esc(query) + '</button></td><td>' + text + '</td></tr>';
    }

    var TOP_TAGS = 40;

    function renderSection(el, data2, prefix, emptyText) {
        if (!el) { return; }
        if (!data2 || (!data2.genres.length && !data2.tags.length)) {
            el.innerHTML = '<span class="hs-muted">' + emptyText + '</span>';
            return;
        }
        var html = '<div class="hs-sub">' + esc(t('genres')) + '</div><div class="hs-chips">' +
            data2.genres.map(function (g) { return chip(prefix + g.name, prefix + g.name, g.count); }).join('') + '</div>';
        if (data2.tags.length) {
            var top = data2.tags.slice(0, TOP_TAGS);
            html += '<div class="hs-sub">' + esc(t('top_tags')) + '</div><div class="hs-chips hs-tags">' +
                top.map(function (t) { return chip(prefix + t.name, prefix + t.name, t.count); }).join('') + '</div>';
            if (data2.tags.length > TOP_TAGS) {
                html += '<button type="button" class="hs-more">' + esc(t('all_tags', { n: data2.tags.length })) + '</button>';
            }
        }
        el.innerHTML = html;
        var more = el.querySelector('.hs-more');
        if (more) {
            more.addEventListener('click', function (e) {
                e.stopPropagation();
                var all = data2.tags.slice().sort(function (a, b) { return a.name.localeCompare(b.name, LANG); });
                el.querySelector('.hs-tags').innerHTML = all.map(function (t) { return chip(prefix + t.name, prefix + t.name, t.count); }).join('');
                el.querySelector('.hs-tags').previousElementSibling.textContent = t('all_az');
                more.remove();
            });
        }
    }

    function injectHelpCss() {
        if (document.getElementById('smartsearch-help-css')) { return; }
        var css =
            '.hs-help-btn{background:none;border:1px solid rgba(255,255,255,.35);color:inherit;border-radius:50%;' +
                'width:30px;height:30px;min-width:30px;padding:0;margin:0 0 0 .6em;cursor:pointer;font-weight:bold;font-size:15px;' +
                'line-height:28px;text-align:center;position:relative;flex-shrink:0;}' +
            '.hs-help-btn:hover{background:#00a4dc;border-color:#00a4dc;color:#fff;}' +
            '.hs-help-btn.hs-help-btn-hdr{width:22px;height:22px;min-width:22px;line-height:20px;font-size:12px;margin:0 .2em 0 .4em;top:0!important;}' +
            '.hs-count{display:none;box-sizing:border-box;height:30px;min-width:30px;padding:0 .7em;margin:0 0 0 .5em;border-radius:15px;' +
                'background:rgba(0,164,220,.18);border:1px solid rgba(0,164,220,.6);color:inherit;font-size:14px;font-weight:bold;' +
                'line-height:28px;text-align:center;white-space:nowrap;position:relative;flex-shrink:0;cursor:default;}' +
            '#hs-help-overlay{position:fixed;inset:0;z-index:2147483647;background:rgba(0,0,0,.7);display:flex;align-items:flex-start;justify-content:center;overflow-y:auto;padding:4vh 2vw;}' +
            '#hs-help{background:#1c1c1c;color:#ddd;border-radius:10px;max-width:980px;width:100%;padding:1.4em 1.8em;box-shadow:0 10px 40px rgba(0,0,0,.7);position:relative;}' +
            '#hs-help h2{margin:.2em 0 .6em;font-size:1.4em;}' +
            '#hs-help h3{margin:1.3em 0 .5em;font-size:1.05em;color:#fff;}' +
            '#hs-help table{border-collapse:collapse;}' +
            '#hs-help td{padding:.25em 1.4em .25em 0;vertical-align:top;}' +
            '#hs-help code{background:rgba(255,255,255,.08);padding:0 .35em;border-radius:3px;color:#fff;}' +
            '#hs-help .hs-chips{display:flex;flex-wrap:wrap;gap:.4em;}' +
            '#hs-help .hs-ex{background:rgba(255,255,255,.08);border:1px solid transparent;color:#fff;border-radius:4px;' +
                'padding:.15em .5em;cursor:pointer;font-family:monospace;font-size:.95em;}' +
            '#hs-help .hs-ex:hover{background:#00a4dc;}' +
            '#hs-help .hs-chip{background:#2c2c2c;border:1px solid #444;color:#ddd;border-radius:999px;padding:.3em .8em;cursor:pointer;font-size:.92em;}' +
            '#hs-help .hs-chip:hover{background:#00a4dc;border-color:#00a4dc;color:#fff;}' +
            '#hs-help .hs-close{position:absolute;top:.6em;right:.8em;background:none;border:none;color:#aaa;font-size:1.6em;cursor:pointer;}' +
            '#hs-help .hs-muted{opacity:.65;font-size:.9em;font-weight:normal;}' +
            '#hs-help .hs-count{opacity:.55;font-size:.85em;margin-left:.2em;}' +
            '#hs-help .hs-sub{margin:.7em 0 .35em;font-size:.9em;opacity:.8;}' +
            '#hs-help .hs-more{margin-top:.6em;background:none;border:1px solid #555;color:#00a4dc;border-radius:6px;padding:.35em .9em;cursor:pointer;}' +
            '#hs-help .hs-more:hover{border-color:#00a4dc;}';
        var style = document.createElement('style');
        style.id = 'smartsearch-help-css';
        style.textContent = css;
        document.head.appendChild(style);
    }

    function closeHelp() {
        var o = document.getElementById('hs-help-overlay');
        if (o) { o.remove(); }
    }

    function runSearch(q) {
        closeHelp();
        var input = document.querySelector('#searchPage #searchTextInput, #searchPage input.searchfields-txtSearch');
        if (input) {
            hide();
            input.blur();
            setInputValue(input, q);
            window.scrollTo(0, 0);
        } else {
            window.location.hash = '#/search?query=' + encodeURIComponent(q);
        }
    }

    function admHelp() {
        if (!PRIV) { return ''; }
        var f = data.formats || {};
        function chips(list) { return '<div class="hs-chips">' + list.map(function (x) { return chip('#' + x, '#' + x); }).join('') + '</div>'; }
        return '<h3>' + esc(t('adm_h')) + '</h3>' +
            '<p class="hs-muted" style="margin:.2em 0 .6em">' + esc(t('adm_d')) + '</p>' +
            '<table>' +
            ex('#mkv', esc(t('adm_ex_fmt'))) +
            ex('#hevc', esc(t('adm_ex_vid'))) +
            ex('#dts', esc(t('adm_ex_aud'))) +
            ex('#<720', esc(t('adm_ex_res'))) +
            '</table>' +
            '<h4 style="margin:.8em 0 .3em">' + esc(t('adm_fmt')) + '</h4>' + chips(f.container || []) +
            '<h4 style="margin:.8em 0 .3em">' + esc(t('adm_vid')) + '</h4>' + chips(f.video || []) +
            '<h4 style="margin:.8em 0 .3em">' + esc(t('adm_aud')) + '</h4>' + chips(f.audio || []) +
            '<h4 style="margin:.8em 0 .3em">' + esc(t('adm_res')) + '</h4>' + chips(RES);
    }

    // Fremde Such-Dropdowns (z. B. vom Ratings-Plugin) liegen ganz oben und würden die Hilfe verdecken.
    function hideForeignDropdowns() {
        ['searchDropdown'].forEach(function (id) {
            var d = document.getElementById(id);
            if (d) { d.classList.remove('visible'); }
        });
    }

    function openHelp() {
        injectHelpCss();
        closeHelp();
        hideForeignDropdowns();
        var overlay = document.createElement('div');
        overlay.id = 'hs-help-overlay';
        overlay.innerHTML =
            '<div id="hs-help" role="dialog" aria-label="' + esc(t('help_aria')) + '">' +
            '<button type="button" class="hs-close" aria-label="' + esc(t('close')) + '">×</button>' +
            '<h2>' + esc(t('help_t')) + '</h2>' +
            '<table>' +
            ex('#Action', esc(t('ex_m'))) +
            ex('##Action', esc(t('ex_s'))) +
            ex('#Action #' + t('comedy'), esc(t('both'))) +
            ex('#Action|#Thriller', esc(t('oneof'))) +
            ex('#Action -#Horror', esc(t('ex_not'))) +
            ex('#Action 1990-1999', esc(t('years2')).replace('{a}', '<code>#90' + FK.dec + '</code>')) +
            ex('#' + FK.stars + '<3', esc(t('ex_stars')).replace('{a}', '<code>#' + FK.stars + '>7</code>').replace('{b}', '<code>#Action #' + FK.stars + '>7</code>')) +
            (data.semantic === true ? ex(t('sem_example'), esc(t('ex_sem'))) : '') +
            '</table>' +
            '<p class="hs-muted">' + esc(t('count_help')) + '</p>' +
            '<p class="hs-muted">' + esc(t('help_note')).replace('{a}', '<code>#comedy</code>').replace('{b}', '<code>#Komödie</code>').replace('{c}', '<code>' + esc(t('prefix_ex')) + '</code>') + '</p>' +
            (data.semantic === true ?
                '<h3>' + esc(t('sem_help_h')) + '</h3>' +
                '<p style="margin:.2em 0 .6em">' + esc(t('sem_help_d')).replace('{q}', '<code>?</code>') + '</p>' +
                '<div class="hs-chips">' +
                    [t('sem_example'), t('sem_ex2'), t('sem_ex3')].map(function (x) { return chip(x, x); }).join('') +
                '</div>' +
                '<p style="margin:.6em 0 .3em">' + esc(t('sem_people')).replace('{a}', '') + '</p>' +
                '<div class="hs-chips">' + chip(t('sem_ex_person'), t('sem_ex_person')) + '</div>' +
                (data.smart === true ?
                    '<p style="margin:.6em 0 .3em">' + esc(t('sem_smart')) + '</p>' +
                    '<div class="hs-chips">' + chip(t('sem_ex_smart'), t('sem_ex_smart')) + '</div>' : '') +
                '<p class="hs-muted">' + esc(t('sem_help_note')).replace('{q}', '<code>?</code>') + '</p>' : '') +
            ((data.links && data.links.length) ?
                '<h3>' + esc(t('own_tags')) + '</h3><div class="hs-chips">' +
                    data.links.map(function (l) { return chip('#' + l, '#' + l); }).join('') +
                '</div>' : '') +
            admHelp() +
            '<h3>' + esc(t('filters')) + '</h3>' +
            '<div class="hs-chips">' +
                SPECIAL.filter(function (f) { return f !== '70' + FK.dec; })
                    .map(function (f) { return chip('#' + f, '#' + f); }).join('') +
            '</div>' +
            '<h3>' + esc(t('movies')) + ' <span class="hs-muted">' + esc(t('with1')) + '</span></h3><div id="hs-help-movies"><span class="hs-muted">' + esc(t('loading')) + '</span></div>' +
            '<h3>' + esc(t('series')) + ' <span class="hs-muted">' + esc(t('with2')) + '</span></h3><div id="hs-help-series"><span class="hs-muted">' + esc(t('loading')) + '</span></div>' +
            '<p class="hs-muted" style="margin-top:1.4em">' + esc(t('click_note')) + '</p>' +
            '</div>';
        overlay.addEventListener('click', function (e) {
            if (e.target === overlay || e.target.closest('.hs-close')) { closeHelp(); return; }
            var c = e.target.closest('.hs-chip, .hs-ex');
            if (c) { runSearch(c.getAttribute('data-q')); }
        });
        document.body.appendChild(overlay);

        loadTermsByType().then(function (tt) {
            renderSection(document.getElementById('hs-help-movies'), tt && tt.movies, '#', esc(t('none_m')));
            renderSection(document.getElementById('hs-help-series'), tt && tt.series, '##', esc(t('none_s')));
        });
    }

    document.addEventListener('keydown', function (e) {
        if (e.key === 'Escape' && document.getElementById('hs-help-overlay')) { closeHelp(); e.stopPropagation(); }
    }, true);

    function ensureHelpButton() {
        if (data.help === false) { return; }
        var inner = document.querySelector('#searchPage .searchFieldsInner');
        if (!inner || inner.querySelector('.hs-help-btn')) { return; }
        injectHelpCss();
        var btn = document.createElement('button');
        btn.type = 'button';
        btn.className = 'hs-help-btn';
        btn.title = t('btn_t');
        btn.textContent = '?';
        btn.addEventListener('click', function (e) { e.preventDefault(); withPriv(function () { openHelp(); }); });
        inner.appendChild(btn);
        var cnt = document.createElement('span');
        cnt.className = 'hs-count';
        inner.appendChild(cnt);
        lastCountQuery = null;
        alignHelpButton();
    }

    // ---------- (?) auch in fremden Suchleisten oben in der Kopfzeile (z. B. Ratings-Plugin) ----------
    // Dort gibt es keine eigene Suchseite; die Beispiele aus der Hilfe öffnen dann die normale Jellyfin-Suche.
    var FOREIGN_SEARCH_FIELDS = ['#headerSearchField'];
    function ensureHeaderHelpButtons() {
        if (data.help === false) { return; }
        FOREIGN_SEARCH_FIELDS.forEach(function (sel) {
            var field = document.querySelector(sel);
            if (!field || field.querySelector('.hs-help-btn')) { return; }
            injectHelpCss();
            var btn = document.createElement('button');
            btn.type = 'button';
            btn.className = 'hs-help-btn hs-help-btn-hdr';
            btn.title = t('btn_t');
            btn.textContent = '?';
            // Nicht an die fremde Suchleiste weiterreichen (die würde sonst ihr Ergebnisfenster öffnen).
            ['mousedown', 'pointerdown', 'focus'].forEach(function (ev) { btn.addEventListener(ev, function (e) { e.stopPropagation(); }); });
            btn.addEventListener('click', function (e) {
                e.preventDefault();
                e.stopPropagation();
                withPriv(function () { openHelp(); });
            });
            field.appendChild(btn);
        });
    }

    // ---------- Anzahl der Treffer rechts neben dem (?) ----------
    var lastCountQuery = null;
    var countTimer = null;
    var countSeq = 0;
    function updateCount() {
        var el = document.querySelector('#searchPage .hs-count');
        if (!el) { return; }
        var q = currentQuery().trim();
        if (q === lastCountQuery) { return; }
        lastCountQuery = q;
        clearTimeout(countTimer);
        var isHash = /^-?#/.test(q) && q.replace(/[-#\s|]/g, '').length > 0;
        var isSem = data.semantic === true && /^\?/.test(q) && q.replace(/^\?\s*/, '').length >= 3;
        if (!isHash && !isSem) { el.style.display = 'none'; return; }
        var types = isSem ? 'Movie,Series' : (/^-?##/.test(q) ? 'Series' : 'Movie');
        var seq = ++countSeq;
        countTimer = setTimeout(function () {
            var api = apiClient();
            if (!api) { return; }
            el.textContent = '…';
            el.title = '';
            el.style.display = 'inline-block';
            alignHelpButton();
            api.getJSON(api.getUrl('Search/Hints', { searchTerm: q, UserId: api.getCurrentUserId(), IncludeItemTypes: types, Limit: 10000 }))
                .then(function (r) {
                    if (seq !== countSeq) { return; }
                    var n = (r && typeof r.TotalRecordCount === 'number') ? r.TotalRecordCount : ((r && r.SearchHints) || []).length;
                    el.textContent = String(n);
                    el.title = t('count_t', { n: n });
                    alignHelpButton();
                }, function () { if (seq === countSeq) { el.style.display = 'none'; } });
        }, 450);
    }

    // Senkrecht genau auf die Mitte des Eingabefelds setzen (der Container hat oben Platz fürs Label).
    function alignHelpButton() {
        var btn = document.querySelector('#searchPage .hs-help-btn');
        var input = document.querySelector('#searchPage #searchTextInput, #searchPage input.searchfields-txtSearch');
        if (!btn || !input || !btn.offsetParent) { return; }
        btn.style.top = '0px';
        var bi = input.getBoundingClientRect();
        var bb = btn.getBoundingClientRect();
        var diff = Math.round((bi.top + bi.height / 2) - (bb.top + bb.height / 2));
        btn.style.top = diff + 'px';
        // Anzahl genauso auf die Mitte des Eingabefelds setzen.
        var cnt = document.querySelector('#searchPage .hs-count');
        if (cnt && cnt.offsetParent) {
            cnt.style.top = '0px';
            var bc = cnt.getBoundingClientRect();
            cnt.style.top = Math.round((bi.top + bi.height / 2) - (bc.top + bc.height / 2)) + 'px';
        }
    }

    window.addEventListener('resize', alignHelpButton);

    setInterval(function () { ensureHelpButton(); ensureHeaderHelpButtons(); alignHelpButton(); updateCount(); }, 500);

    // Jellyfin baut die Seiten ohne Neuladen um – leicht und regelmäßig nachsehen.
    setInterval(updateGrid, 400);
    document.addEventListener('viewshow', updateGrid, true);
})();
