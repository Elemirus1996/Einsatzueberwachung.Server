// Gebäude-Lagekarte (#108): Interaktive Leaflet-basierte Etagen-Lagekarte (L.CRS.Simple).
// Alle Markerpositionen werden prozentual (0..100 % von Bildbreite und Bildhöhe) geführt,
// sodass Zoom, Bildschirmgröße und Bildauflösung die Verankerung nicht verändern.

(function () {
    const instances = new Map();
    const markerScalePreferenceKey = "gebaeude-marker-scale-percent";

    function pctToLatLng(xPct, yPct, width, height) {
        const clampedX = Math.max(0, Math.min(100, Number(xPct) || 0));
        const clampedY = Math.max(0, Math.min(100, Number(yPct) || 0));
        const pxX = (clampedX / 100) * width;
        const pxY = (clampedY / 100) * height;
        return [height - pxY, pxX];
    }

    function latLngToPct(latlng, width, height) {
        if (!width || !height) return { xPercent: 50, yPercent: 50 };
        const pxX = latlng.lng;
        const pxY = height - latlng.lat;
        const xPct = Math.max(0, Math.min(100, (pxX / width) * 100));
        const yPct = Math.max(0, Math.min(100, (pxY / height) * 100));
        return {
            xPercent: Math.round(xPct * 10000) / 10000,
            yPercent: Math.round(yPct * 10000) / 10000
        };
    }

    function escapeHtml(s) {
        if (s == null) return "";
        return String(s)
            .replace(/&/g, "&amp;")
            .replace(/</g, "&lt;")
            .replace(/>/g, "&gt;")
            .replace(/"/g, "&quot;");
    }

    function buildMarkerSvg(m) {
        const typ = m.typ;
        const solved = !!m.istGefahrGeloest;

        switch (typ) {
            case "InAbsuche":
                return `<svg viewBox="0 0 36 36" class="gb-stamp-svg" aria-hidden="true">
                    <rect x="3" y="3" width="30" height="30" rx="6" fill="#d97706" stroke="#ffffff" stroke-width="2.5"/>
                    <line x1="11" y1="26" x2="25" y2="10" stroke="#ffffff" stroke-width="4" stroke-linecap="round"/>
                </svg>`;
            case "AbgesuchtFrei":
                return `<svg viewBox="0 0 36 36" class="gb-stamp-svg" aria-hidden="true">
                    <rect x="3" y="3" width="30" height="30" rx="6" fill="#1e8e3e" stroke="#ffffff" stroke-width="2.5"/>
                    <line x1="11" y1="11" x2="25" y2="25" stroke="#ffffff" stroke-width="3.8" stroke-linecap="round"/>
                    <line x1="25" y1="11" x2="11" y2="25" stroke="#ffffff" stroke-width="3.8" stroke-linecap="round"/>
                </svg>`;
            case "Gesperrt":
                return `<svg viewBox="0 0 36 36" class="gb-stamp-svg" aria-hidden="true">
                    <polygon points="11,3 25,3 33,11 33,25 25,33 11,33 3,25 3,11" fill="#c92a2a" stroke="#ffffff" stroke-width="2.5"/>
                    <line x1="11.5" y1="11.5" x2="24.5" y2="24.5" stroke="#ffffff" stroke-width="3.8" stroke-linecap="round"/>
                    <line x1="24.5" y1="11.5" x2="11.5" y2="24.5" stroke="#ffffff" stroke-width="3.8" stroke-linecap="round"/>
                </svg>`;
            case "NachsucheErforderlich":
                return `<svg viewBox="0 0 36 36" class="gb-stamp-svg" aria-hidden="true">
                    <polygon points="18,2 34,18 18,34 2,18" fill="#e67700" stroke="#ffffff" stroke-width="2.5"/>
                    <text x="18" y="23.5" text-anchor="middle" fill="#ffffff" font-size="17" font-weight="800" font-family="Segoe UI, sans-serif">?</text>
                </svg>`;
            case "Lebendfund": {
                const countLabel = m.personenAnzahl > 1 ? `L${m.personenAnzahl}` : "L";
                const fontSize = countLabel.length > 2 ? "11" : countLabel.length === 2 ? "13" : "16";
                return `<svg viewBox="0 0 36 36" class="gb-stamp-svg" aria-hidden="true">
                    <circle cx="18" cy="18" r="15" fill="#0ca678" stroke="#ffffff" stroke-width="2.8"/>
                    <text x="18" y="23.5" text-anchor="middle" fill="#ffffff" font-size="${fontSize}" font-weight="800" font-family="Segoe UI, sans-serif">${escapeHtml(countLabel)}</text>
                </svg>`;
            }
            case "Totfund": {
                const countLabel = m.personenAnzahl > 1 ? `D${m.personenAnzahl}` : "D";
                const fontSize = countLabel.length > 2 ? "11" : countLabel.length === 2 ? "13" : "16";
                return `<svg viewBox="0 0 36 36" class="gb-stamp-svg" aria-hidden="true">
                    <circle cx="18" cy="18" r="15" fill="#181b20" stroke="#ffffff" stroke-width="2.8"/>
                    <text x="18" y="23.5" text-anchor="middle" fill="#ffffff" font-size="${fontSize}" font-weight="800" font-family="Segoe UI, sans-serif">${escapeHtml(countLabel)}</text>
                </svg>`;
            }
            case "SpurGegenstand":
                return `<svg viewBox="0 0 36 36" class="gb-stamp-svg" aria-hidden="true">
                    <circle cx="18" cy="18" r="15" fill="#1c7ed6" stroke="#ffffff" stroke-width="2.5"/>
                    <circle cx="16" cy="16" r="5.5" fill="none" stroke="#ffffff" stroke-width="2.6"/>
                    <line x1="20.2" y1="20.2" x2="25.5" y2="25.5" stroke="#ffffff" stroke-width="2.8" stroke-linecap="round"/>
                </svg>`;
            case "K9Anzeige":
                return `<svg viewBox="0 0 36 36" class="gb-stamp-svg" aria-hidden="true">
                    <rect x="3" y="3" width="30" height="30" rx="15" fill="#7048e8" stroke="#ffffff" stroke-width="2.5"/>
                    <text x="18" y="22.5" text-anchor="middle" fill="#ffffff" font-size="12.5" font-weight="800" font-family="Segoe UI, sans-serif">K9</text>
                </svg>`;
            case "WitterungLuftzug":
                return `<svg viewBox="0 0 36 36" class="gb-stamp-svg" aria-hidden="true">
                    <rect x="3" y="3" width="30" height="30" rx="15" fill="#0c8599" stroke="#ffffff" stroke-width="2.5"/>
                    <path d="M9 15h13a2.5 2.5 0 1 0-2.5-2.5M8 19.5h17a2.5 2.5 0 1 1-2.5 2.5M11 24h9" fill="none" stroke="#ffffff" stroke-width="2.3" stroke-linecap="round"/>
                </svg>`;
            case "AkuteGefahr":
                return `<svg viewBox="0 0 36 36" class="gb-stamp-svg" aria-hidden="true">
                    <polygon points="18,3 34,32 2,32" fill="${solved ? "#5c6470" : "#e03131"}" stroke="#ffffff" stroke-width="2.5" stroke-linejoin="round"/>
                    <text x="18" y="28.5" text-anchor="middle" fill="#ffffff" font-size="17" font-weight="900" font-family="Segoe UI, sans-serif">${solved ? "✓" : "!"}</text>
                </svg>`;
            default:
                return `<svg viewBox="0 0 36 36" class="gb-stamp-svg" aria-hidden="true">
                    <circle cx="18" cy="18" r="14" fill="#495057" stroke="#ffffff" stroke-width="2.5"/>
                </svg>`;
        }
    }

    function buildMarkerHtml(m, isSelected) {
        const classes = ["gb-map-marker"];
        if (isSelected) classes.push("is-selected");
        if (m.typ === "AkuteGefahr" && !m.istGefahrGeloest) classes.push("is-active-hazard");
        if (m.typ === "AkuteGefahr" && m.istGefahrGeloest) classes.push("is-resolved-hazard");

        const sub = m.raumBezeichnung
            ? `${escapeHtml(m.displayId)} · ${escapeHtml(m.raumBezeichnung)}`
            : escapeHtml(m.displayId);

        return `<div class="${classes.join(" ")}" data-marker-id="${escapeHtml(m.id)}">
            ${buildMarkerSvg(m)}
            <span class="gb-map-marker-label">${sub}</span>
        </div>`;
    }

    function buildTooltipHtml(m) {
        const lines = [`<strong>${escapeHtml(m.displayId)} — ${escapeHtml(m.typDisplay)}</strong>`];
        if (m.raumBezeichnung) lines.push(`Raum: ${escapeHtml(m.raumBezeichnung)}`);
        if (m.assignedTeamName) lines.push(`Team: ${escapeHtml(m.assignedTeamName)}`);
        if (m.sperrgrund) lines.push(`Sperrgrund: ${escapeHtml(m.sperrgrund)}`);
        if (m.personenInfo) lines.push(escapeHtml(m.personenInfo));
        if (m.bemerkung) lines.push(escapeHtml(m.bemerkung));
        if (m.fotoCount > 0) lines.push(`Fotos: ${m.fotoCount}`);
        return lines.join("<br/>");
    }

    function init(elementId, dotnetRef) {
        const el = document.getElementById(elementId);
        if (!el) return false;

        if (instances.has(elementId)) {
            dispose(elementId);
        }

        const map = L.map(el, {
            crs: L.CRS.Simple,
            minZoom: -4,
            maxZoom: 4,
            zoomSnap: 0.25,
            zoomDelta: 0.5,
            zoomControl: true,
            attributionControl: false
        });

        const inst = {
            map,
            el,
            dotnetRef,
            imageLayer: null,
            markersLayer: L.layerGroup().addTo(map),
            markerMap: new Map(),
            width: 0,
            height: 0,
            markerBaseZoom: map.getZoom(),
            markerScale: 1,
            currentPlanKey: null,
            placementActive: false,
            dragEnabled: true,
            selectedMarkerId: null,
            keyHandler: null,
            focusHandler: null,
            resizeObserver: null
        };

        map.on("zoomanim", (event) => updateMarkerScale(inst, event.zoom));
        map.on("zoomend", () => updateMarkerScale(inst, map.getZoom()));

        map.on("click", (ev) => {
            if (!inst.width || !inst.height || !inst.dotnetRef) return;
            if (inst.placementActive) {
                const pxX = ev.latlng.lng;
                const pxY = inst.height - ev.latlng.lat;
                if (pxX < 0 || pxX > inst.width || pxY < 0 || pxY > inst.height) return;
                const coords = latLngToPct(ev.latlng, inst.width, inst.height);
                inst.dotnetRef.invokeMethodAsync("OnMapStampClicked", coords.xPercent, coords.yPercent)
                    .catch(() => { /* ignore */ });
            } else {
                inst.dotnetRef.invokeMethodAsync("OnMapBackgroundClicked")
                    .catch(() => { /* ignore */ });
            }
        });

        const focusWithoutScroll = () => {
            if (document.activeElement !== el) {
                el.focus({ preventScroll: true });
            }
        };
        el.addEventListener("mousedown", focusWithoutScroll, true);
        inst.focusHandler = focusWithoutScroll;

        const keyHandler = (ev) => {
            const tag = (ev.target && ev.target.tagName ? ev.target.tagName : "").toLowerCase();
            if (tag === "input" || tag === "textarea" || tag === "select" || (ev.target && ev.target.isContentEditable)) {
                return;
            }
            if (ev.key === "Escape" && inst.placementActive && inst.dotnetRef) {
                inst.dotnetRef.invokeMethodAsync("OnEscapePressed").catch(() => { /* ignore */ });
            } else if (ev.key === "Delete" && inst.selectedMarkerId && inst.dotnetRef) {
                ev.preventDefault();
                inst.dotnetRef.invokeMethodAsync("OnDeleteSelectedKey").catch(() => { /* ignore */ });
            }
        };
        document.addEventListener("keydown", keyHandler);
        inst.keyHandler = keyHandler;

        if (typeof ResizeObserver !== "undefined") {
            const ro = new ResizeObserver(() => {
                try { inst.map.invalidateSize(false); } catch { /* ignore */ }
            });
            ro.observe(el);
            inst.resizeObserver = ro;
        }

        instances.set(elementId, inst);
        return true;
    }

    function loadPlan(elementId, planInfo) {
        const inst = instances.get(elementId);
        if (!inst) return;

        if (!planInfo || !planInfo.imageUrl || !planInfo.width || !planInfo.height) {
            if (inst.imageLayer) {
                inst.map.removeLayer(inst.imageLayer);
                inst.imageLayer = null;
            }
            inst.markersLayer.clearLayers();
            inst.markerMap.clear();
            inst.width = 0;
            inst.height = 0;
            inst.currentPlanKey = null;
            return;
        }

        const planKey = `${planInfo.etageId}|${planInfo.imageUrl}|${planInfo.width}x${planInfo.height}`;
        const samePlan = inst.currentPlanKey === planKey;

        if (!samePlan) {
            if (inst.imageLayer) {
                inst.map.removeLayer(inst.imageLayer);
            }
            inst.width = planInfo.width;
            inst.height = planInfo.height;
            inst.currentPlanKey = planKey;

            const bounds = [[0, 0], [inst.height, inst.width]];
            inst.imageLayer = L.imageOverlay(planInfo.imageUrl, bounds).addTo(inst.map);
            inst.map.setMaxBounds([[-inst.height * 0.35, -inst.width * 0.35], [inst.height * 1.35, inst.width * 1.35]]);
            inst.map.invalidateSize(false);
            inst.map.fitBounds(bounds, { padding: [16, 16], animate: false });
            inst.markerBaseZoom = inst.map.getZoom();
            updateMarkerScale(inst, inst.markerBaseZoom);
        }
    }

    function fitPlan(elementId) {
        const inst = instances.get(elementId);
        if (!inst || !inst.width || !inst.height) return;
        inst.map.invalidateSize(false);
        inst.map.fitBounds([[0, 0], [inst.height, inst.width]], { padding: [16, 16], animate: false });
        inst.markerBaseZoom = inst.map.getZoom();
        updateMarkerScale(inst, inst.markerBaseZoom);
    }

    function refreshSize(elementId) {
        const inst = instances.get(elementId);
        if (!inst) return Promise.resolve();

        return new Promise(resolve => {
            requestAnimationFrame(() => {
                if (instances.get(elementId) === inst) {
                    inst.map.invalidateSize(false);
                }
                resolve();
            });
        });
    }

    function setOptions(elementId, options) {
        const inst = instances.get(elementId);
        if (!inst || !options) return;

        inst.placementActive = !!options.placementActive;
        inst.dragEnabled = options.dragEnabled !== false;
        inst.selectedMarkerId = options.selectedMarkerId || null;
        if (Number.isFinite(options.markerScale) && options.markerScale > 0) {
            inst.markerScale = options.markerScale;
        }

        inst.el.classList.toggle("gb-map-placing", inst.placementActive);
        updateMarkerScale(inst, inst.map.getZoom());

        // Dragging auf bestehenden Markern aktualisieren
        inst.markerMap.forEach((leafletMarker) => {
            if (!leafletMarker.dragging) return;
            if (inst.dragEnabled && !inst.placementActive) {
                leafletMarker.dragging.enable();
            } else {
                leafletMarker.dragging.disable();
            }
        });
    }

    function loadMarkerScalePreference() {
        try {
            const value = Number.parseFloat(localStorage.getItem(markerScalePreferenceKey));
            return Number.isFinite(value) && value >= 1 && value <= 1000 ? value : null;
        } catch (error) {
            console.warn("Die gespeicherte Symbolgröße konnte nicht geladen werden.", error);
            return null;
        }
    }

    function saveMarkerScalePreference(value) {
        if (!Number.isFinite(value) || value < 1 || value > 1000) {
            throw new RangeError("Ungültige Symbolgröße.");
        }
        localStorage.setItem(markerScalePreferenceKey, String(value));
    }

    function updateMarkerScale(inst, zoom) {
        if (!Number.isFinite(zoom) || !Number.isFinite(inst.markerBaseZoom)) return;

        const zoomDelta = zoom - inst.markerBaseZoom;
        const scale = (2 ** zoomDelta) * inst.markerScale;
        inst.markerMap.forEach((leafletMarker) => {
            const marker = leafletMarker.getElement()?.querySelector(".gb-map-marker");
            if (!marker) return;
            marker.style.transform = `scale(${scale.toFixed(6)})`;
            marker.style.transformOrigin = "50% 17px";
            marker.style.transition = "transform 120ms ease-out";
        });
    }

    function renderMarkers(elementId, markers, selectedMarkerId) {
        const inst = instances.get(elementId);
        if (!inst || !inst.width || !inst.height) return;

        inst.selectedMarkerId = selectedMarkerId || null;
        inst.markersLayer.clearLayers();
        inst.markerMap.clear();

        (markers || []).forEach(m => {
            const latlng = pctToLatLng(m.xPercent, m.yPercent, inst.width, inst.height);
            const isSelected = inst.selectedMarkerId && String(m.id).toLowerCase() === String(inst.selectedMarkerId).toLowerCase();

            const icon = L.divIcon({
                className: "gb-leaflet-div-icon",
                html: buildMarkerHtml(m, isSelected),
                iconSize: [40, 46],
                iconAnchor: [20, 17]
            });

            const canDrag = inst.dragEnabled && !inst.placementActive;
            const leafletMarker = L.marker(latlng, {
                icon,
                draggable: canDrag,
                keyboard: true,
                riseOnHover: true
            });

            leafletMarker.bindTooltip(buildTooltipHtml(m), {
                direction: "top",
                offset: [0, -18],
                opacity: 0.96
            });

            leafletMarker.on("click", (ev) => {
                L.DomEvent.stopPropagation(ev);
                if (!inst.dotnetRef) return;
                const orig = ev.originalEvent || {};
                const rect = inst.el.getBoundingClientRect();
                const relX = (orig.clientX || rect.left + rect.width / 2) - rect.left;
                const relY = (orig.clientY || rect.top + rect.height / 2) - rect.top;
                inst.dotnetRef.invokeMethodAsync("OnMarkerClicked", m.id, Math.round(relX), Math.round(relY))
                    .catch(() => { /* ignore */ });
            });

            leafletMarker.on("contextmenu", (ev) => {
                L.DomEvent.stopPropagation(ev);
                if (ev.originalEvent) L.DomEvent.preventDefault(ev.originalEvent);
                if (!inst.dotnetRef) return;
                const orig = ev.originalEvent || {};
                const rect = inst.el.getBoundingClientRect();
                const relX = (orig.clientX || rect.left + rect.width / 2) - rect.left;
                const relY = (orig.clientY || rect.top + rect.height / 2) - rect.top;
                inst.dotnetRef.invokeMethodAsync("OnMarkerContextMenu", m.id, Math.round(relX), Math.round(relY))
                    .catch(() => { /* ignore */ });
            });

            leafletMarker.on("dragend", () => {
                if (!inst.dotnetRef) return;
                const pos = leafletMarker.getLatLng();
                const pct = latLngToPct(pos, inst.width, inst.height);
                // Sofort auf gültigen Bildbereich klemmen
                leafletMarker.setLatLng(pctToLatLng(pct.xPercent, pct.yPercent, inst.width, inst.height));
                inst.dotnetRef.invokeMethodAsync("OnMarkerMoved", m.id, pct.xPercent, pct.yPercent)
                    .catch(() => { /* ignore */ });
            });

            leafletMarker.addTo(inst.markersLayer);
            inst.markerMap.set(String(m.id).toLowerCase(), leafletMarker);
        });
        updateMarkerScale(inst, inst.map.getZoom());
    }

    function dispose(elementId) {
        const inst = instances.get(elementId);
        if (!inst) return;
        if (inst.keyHandler) {
            document.removeEventListener("keydown", inst.keyHandler);
        }
        if (inst.focusHandler) {
            inst.el.removeEventListener("mousedown", inst.focusHandler, true);
        }
        if (inst.resizeObserver) {
            try { inst.resizeObserver.disconnect(); } catch { /* ignore */ }
        }
        try { inst.map.remove(); } catch { /* ignore */ }
        instances.delete(elementId);
    }

    window.gebaeudeMap = {
        init,
        loadPlan,
        fitPlan,
        refreshSize,
        setOptions,
        loadMarkerScalePreference,
        saveMarkerScalePreference,
        renderMarkers,
        dispose
    };
})();
