// Gebäude-Lagekarte (#108): Plan-Upload, mehrseitige PDF-Seitenauswahl (lokales pdf.js),
// 90°-Drehung und interaktives Zuschneiden (Pointer-Events für Maus & Touch).

(function () {
    let pdfjsPromise = null;

    async function ensurePdfJs() {
        if (!pdfjsPromise) {
            pdfjsPromise = import("/lib/pdfjs/pdf.min.js").then(() => {
                const pdfjs = globalThis.pdfjsLib;
                if (!pdfjs) {
                    throw new Error("PDF.js konnte nicht geladen werden.");
                }
                pdfjs.GlobalWorkerOptions.workerSrc = "/lib/pdfjs/pdf.worker.min.js";
                return pdfjs;
            });
        }
        return pdfjsPromise;
    }

    const state = {
        file: null,
        fileName: "",
        isPdf: false,
        pdfDoc: null,
        pdfPageCount: 0,
        selectedPdfPage: 1,
        sourceCanvas: null,   // Unrotierte Quellgrafik für die Vorschau
        rotatedCanvas: null,  // Um quarterTurns gedrehte Grafik
        quarterTurns: 0,      // 0, 1, 2, 3 (im Uhrzeigersinn)
        crop: { left: 0, top: 0, width: 100, height: 100 }, // Prozentwerte auf rotatedCanvas
        previewCanvasId: null,
        dotnetRef: null,
        cleanupPointer: null
    };

    function resetCrop() {
        state.crop = { left: 0, top: 0, width: 100, height: 100 };
        drawEditorCanvas();
        notifyCropChanged();
    }

    function rotate(deltaQuarterTurns) {
        state.quarterTurns = (((state.quarterTurns + deltaQuarterTurns) % 4) + 4) % 4;
        rebuildRotatedCanvas();
        state.crop = { left: 0, top: 0, width: 100, height: 100 };
        drawEditorCanvas();
        notifyCropChanged();
        return state.quarterTurns * 90;
    }

    function rebuildRotatedCanvas() {
        if (!state.sourceCanvas) {
            state.rotatedCanvas = null;
            return;
        }
        const src = state.sourceCanvas;
        const turns = state.quarterTurns;
        const swap = turns === 1 || turns === 3;
        const out = document.createElement("canvas");
        out.width = swap ? src.height : src.width;
        out.height = swap ? src.width : src.height;
        const ctx = out.getContext("2d");
        ctx.fillStyle = "#ffffff";
        ctx.fillRect(0, 0, out.width, out.height);

        ctx.save();
        if (turns === 1) {
            ctx.translate(out.width, 0);
            ctx.rotate(Math.PI / 2);
        } else if (turns === 2) {
            ctx.translate(out.width, out.height);
            ctx.rotate(Math.PI);
        } else if (turns === 3) {
            ctx.translate(0, out.height);
            ctx.rotate((3 * Math.PI) / 2);
        }
        ctx.drawImage(src, 0, 0);
        ctx.restore();
        state.rotatedCanvas = out;
    }

    async function loadFromFileInput(inputId, previewCanvasId, dotnetRef) {
        disposeEditorListeners();
        const input = document.getElementById(inputId);
        if (!input || !input.files || input.files.length === 0) {
            return { ok: false, error: "Keine Datei ausgewählt." };
        }

        const file = input.files[0];
        if (file.size > 30 * 1024 * 1024) {
            return { ok: false, error: "Datei ist größer als 30 MB." };
        }

        state.file = file;
        state.fileName = file.name || "lageplan";
        state.quarterTurns = 0;
        state.crop = { left: 0, top: 0, width: 100, height: 100 };
        state.previewCanvasId = previewCanvasId;
        state.dotnetRef = dotnetRef || null;

        const lower = state.fileName.toLowerCase();
        const isPdf = lower.endsWith(".pdf") || file.type === "application/pdf";
        state.isPdf = isPdf;

        try {
            if (isPdf) {
                const pdfjs = await ensurePdfJs();
                const buffer = await file.arrayBuffer();
                if (state.pdfDoc) {
                    try { await state.pdfDoc.destroy(); } catch { /* ignore */ }
                }
                const loadingTask = pdfjs.getDocument({ data: new Uint8Array(buffer) });
                state.pdfDoc = await loadingTask.promise;
                state.pdfPageCount = state.pdfDoc.numPages;
                state.selectedPdfPage = 1;

                const thumbnails = [];
                const maxThumbs = Math.min(state.pdfPageCount, 40);
                for (let p = 1; p <= maxThumbs; p++) {
                    const page = await state.pdfDoc.getPage(p);
                    const vp0 = page.getViewport({ scale: 1 });
                    const scale = Math.min(180 / Math.max(vp0.width, vp0.height, 1), 1.5);
                    const vp = page.getViewport({ scale });
                    const tc = document.createElement("canvas");
                    tc.width = Math.max(1, Math.round(vp.width));
                    tc.height = Math.max(1, Math.round(vp.height));
                    const tctx = tc.getContext("2d");
                    tctx.fillStyle = "#ffffff";
                    tctx.fillRect(0, 0, tc.width, tc.height);
                    await page.render({ canvasContext: tctx, viewport: vp }).promise;
                    thumbnails.push({
                        pageNumber: p,
                        dataUrl: tc.toDataURL("image/jpeg", 0.78),
                        width: Math.round(vp0.width),
                        height: Math.round(vp0.height)
                    });
                }

                await renderPdfPageToSource(1);
                attachEditorListeners();
                drawEditorCanvas();

                return {
                    ok: true,
                    isPdf: true,
                    fileName: state.fileName,
                    pageCount: state.pdfPageCount,
                    selectedPage: 1,
                    thumbnails: thumbnails
                };
            } else {
                await loadImageFileToSource(file);
                attachEditorListeners();
                drawEditorCanvas();
                return {
                    ok: true,
                    isPdf: false,
                    fileName: state.fileName,
                    pageCount: 1,
                    selectedPage: 1,
                    thumbnails: []
                };
            }
        } catch (err) {
            return {
                ok: false,
                error: "Datei konnte nicht geladen werden: " + (err && err.message ? err.message : String(err))
            };
        }
    }

    async function selectPdfPage(pageNumber) {
        if (!state.isPdf || !state.pdfDoc) return { ok: false, error: "Kein PDF geladen." };
        const p = Math.max(1, Math.min(state.pdfPageCount, pageNumber | 0));
        state.selectedPdfPage = p;
        state.quarterTurns = 0;
        state.crop = { left: 0, top: 0, width: 100, height: 100 };
        await renderPdfPageToSource(p);
        attachEditorListeners();
        drawEditorCanvas();
        notifyCropChanged();
        return { ok: true, selectedPage: p };
    }

    async function renderPdfPageToSource(pageNumber) {
        const page = await state.pdfDoc.getPage(pageNumber);
        const vp0 = page.getViewport({ scale: 1 });
        const maxTargetEdge = 3200;
        const scale = Math.min(maxTargetEdge / Math.max(vp0.width, vp0.height, 1), 4.0);
        const vp = page.getViewport({ scale });

        const c = document.createElement("canvas");
        c.width = Math.max(1, Math.round(vp.width));
        c.height = Math.max(1, Math.round(vp.height));
        const ctx = c.getContext("2d");
        ctx.fillStyle = "#ffffff";
        ctx.fillRect(0, 0, c.width, c.height);
        await page.render({ canvasContext: ctx, viewport: vp }).promise;

        state.sourceCanvas = c;
        rebuildRotatedCanvas();
    }

    async function loadImageFileToSource(file) {
        const url = URL.createObjectURL(file);
        try {
            const img = await loadHtmlImage(url);
            const maxPreviewEdge = 2400;
            const natW = img.naturalWidth || img.width || 1200;
            const natH = img.naturalHeight || img.height || 900;
            const scale = Math.min(1.0, maxPreviewEdge / Math.max(natW, natH, 1));
            const c = document.createElement("canvas");
            c.width = Math.max(1, Math.round(natW * scale));
            c.height = Math.max(1, Math.round(natH * scale));
            const ctx = c.getContext("2d");
            ctx.fillStyle = "#ffffff";
            ctx.fillRect(0, 0, c.width, c.height);
            ctx.drawImage(img, 0, 0, c.width, c.height);
            state.sourceCanvas = c;
            rebuildRotatedCanvas();
        } finally {
            URL.revokeObjectURL(url);
        }
    }

    async function loadExistingPlanUrl(imageUrl, previewCanvasId, dotnetRef) {
        disposeEditorListeners();
        state.file = null;
        state.isPdf = false;
        state.quarterTurns = 0;
        state.crop = { left: 0, top: 0, width: 100, height: 100 };
        state.previewCanvasId = previewCanvasId;
        state.dotnetRef = dotnetRef || null;

        try {
            const img = await loadHtmlImage(imageUrl);
            const natW = img.naturalWidth || img.width || 1200;
            const natH = img.naturalHeight || img.height || 900;
            const scale = Math.min(1.0, 2400 / Math.max(natW, natH, 1));
            const c = document.createElement("canvas");
            c.width = Math.max(1, Math.round(natW * scale));
            c.height = Math.max(1, Math.round(natH * scale));
            const ctx = c.getContext("2d");
            ctx.fillStyle = "#ffffff";
            ctx.fillRect(0, 0, c.width, c.height);
            ctx.drawImage(img, 0, 0, c.width, c.height);
            state.sourceCanvas = c;
            rebuildRotatedCanvas();
            attachEditorListeners();
            drawEditorCanvas();
            return { ok: true };
        } catch (err) {
            return { ok: false, error: "Bestehender Plan konnte nicht geladen werden." };
        }
    }

    function loadHtmlImage(src) {
        return new Promise((resolve, reject) => {
            const img = new Image();
            img.onload = () => resolve(img);
            img.onerror = () => reject(new Error("Bild konnte nicht dekodiert werden."));
            img.src = src;
        });
    }

    function getTransformState() {
        return {
            quarterTurns: state.quarterTurns,
            cropLeft: round2(state.crop.left),
            cropTop: round2(state.crop.top),
            cropWidth: round2(state.crop.width),
            cropHeight: round2(state.crop.height)
        };
    }

    async function uploadPreparedPlan(etageId) {
        if (!state.sourceCanvas) {
            return { ok: false, error: "Kein Plan geladen." };
        }

        const form = new FormData();
        const t = getTransformState();

        if (state.isPdf) {
            // Gerenderte PDF-Seite in voller Auflösung als PNG senden; Drehung & Zuschnitt erledigt SkiaSharp serverseitig
            const blob = await canvasToPngBlob(state.sourceCanvas);
            const baseName = state.fileName.replace(/\.pdf$/i, "");
            const syntheticName = `${baseName}-seite-${state.selectedPdfPage}.png`;
            const displayName = state.pdfPageCount > 1
                ? `${state.fileName} (Seite ${state.selectedPdfPage}/${state.pdfPageCount})`
                : state.fileName;
            form.append("file", blob, syntheticName);
            form.append("displayName", displayName);
        } else if (state.file) {
            form.append("file", state.file, state.fileName);
            form.append("displayName", state.fileName);
        } else {
            return { ok: false, error: "Keine Quelldatei vorhanden." };
        }

        form.append("quarterTurns", String(t.quarterTurns));
        form.append("cropLeft", String(t.cropLeft));
        form.append("cropTop", String(t.cropTop));
        form.append("cropWidth", String(t.cropWidth));
        form.append("cropHeight", String(t.cropHeight));

        const resp = await fetch(`/api/gebaeude/etagen/${encodeURIComponent(etageId)}/plan`, {
            method: "POST",
            credentials: "same-origin",
            body: form
        });

        if (!resp.ok) {
            let errText = `Upload fehlgeschlagen (HTTP ${resp.status}).`;
            try {
                const payload = await resp.json();
                if (payload && payload.error) errText = payload.error;
            } catch { /* ignore */ }
            return { ok: false, error: errText };
        }

        return { ok: true };
    }

    async function uploadMarkerPhotoFromInput(markerId, inputId, caption) {
        const input = document.getElementById(inputId);
        if (!input || !input.files || input.files.length === 0) {
            return { ok: false, error: "Kein Foto ausgewählt." };
        }

        const file = input.files[0];
        const form = new FormData();
        form.append("file", file, file.name || "foto.jpg");
        if (caption) form.append("caption", caption);

        const resp = await fetch(`/api/gebaeude/marker/${encodeURIComponent(markerId)}/fotos`, {
            method: "POST",
            credentials: "same-origin",
            body: form
        });

        if (!resp.ok) {
            let errText = `Foto-Upload fehlgeschlagen (HTTP ${resp.status}).`;
            try {
                const payload = await resp.json();
                if (payload && payload.error) errText = payload.error;
            } catch { /* ignore */ }
            return { ok: false, error: errText };
        }

        input.value = "";
        return { ok: true };
    }

    function canvasToPngBlob(canvas) {
        return new Promise((resolve, reject) => {
            canvas.toBlob(blob => {
                if (blob) resolve(blob);
                else reject(new Error("PNG-Kodierung fehlgeschlagen."));
            }, "image/png");
        });
    }

    function computeImagePlacement(canvas) {
        if (!state.rotatedCanvas) return null;
        const pad = 18;
        const availW = Math.max(40, canvas.width - pad * 2);
        const availH = Math.max(40, canvas.height - pad * 2);
        const imgW = state.rotatedCanvas.width;
        const imgH = state.rotatedCanvas.height;
        const scale = Math.min(availW / imgW, availH / imgH);
        const drawW = imgW * scale;
        const drawH = imgH * scale;
        const drawX = (canvas.width - drawW) / 2;
        const drawY = (canvas.height - drawH) / 2;
        return { drawX, drawY, drawW, drawH };
    }

    function drawEditorCanvas() {
        if (!state.previewCanvasId || !state.rotatedCanvas) return;
        const canvas = document.getElementById(state.previewCanvasId);
        if (!canvas) return;

        const rect = canvas.getBoundingClientRect();
        const targetW = Math.max(320, Math.round(rect.width || 680));
        const targetH = Math.max(240, Math.round(rect.height || 420));
        if (canvas.width !== targetW || canvas.height !== targetH) {
            canvas.width = targetW;
            canvas.height = targetH;
        }

        const ctx = canvas.getContext("2d");
        ctx.clearRect(0, 0, canvas.width, canvas.height);

        const box = computeImagePlacement(canvas);
        if (!box) return;

        // Gedrehtes Bild zeichnen
        ctx.fillStyle = "#ffffff";
        ctx.fillRect(box.drawX, box.drawY, box.drawW, box.drawH);
        ctx.drawImage(state.rotatedCanvas, box.drawX, box.drawY, box.drawW, box.drawH);

        // Zuschnitt-Rechteck in Canvas-Koordinaten
        const cx = box.drawX + (state.crop.left / 100) * box.drawW;
        const cy = box.drawY + (state.crop.top / 100) * box.drawH;
        const cw = (state.crop.width / 100) * box.drawW;
        const ch = (state.crop.height / 100) * box.drawH;

        // Abgedunkelter Außenbereich außerhalb des Zuschnitts
        ctx.fillStyle = "rgba(15, 23, 32, 0.52)";
        ctx.fillRect(box.drawX, box.drawY, box.drawW, Math.max(0, cy - box.drawY));
        ctx.fillRect(box.drawX, cy + ch, box.drawW, Math.max(0, box.drawY + box.drawH - (cy + ch)));
        ctx.fillRect(box.drawX, cy, Math.max(0, cx - box.drawX), ch);
        ctx.fillRect(cx + cw, cy, Math.max(0, box.drawX + box.drawW - (cx + cw)), ch);

        // Rahmen & Drittel-Hilfslinien
        ctx.strokeStyle = "#1f6fbe";
        ctx.lineWidth = 2;
        ctx.strokeRect(cx, cy, cw, ch);

        ctx.strokeStyle = "rgba(31, 111, 190, 0.35)";
        ctx.lineWidth = 1;
        ctx.beginPath();
        ctx.moveTo(cx + cw / 3, cy); ctx.lineTo(cx + cw / 3, cy + ch);
        ctx.moveTo(cx + (2 * cw) / 3, cy); ctx.lineTo(cx + (2 * cw) / 3, cy + ch);
        ctx.moveTo(cx, cy + ch / 3); ctx.lineTo(cx + cw, cy + ch / 3);
        ctx.moveTo(cx, cy + (2 * ch) / 3); ctx.lineTo(cx + cw, cy + (2 * ch) / 3);
        ctx.stroke();

        // 8 Anfasspunkte (Ecken + Kantenmitten)
        const handles = [
            [cx, cy], [cx + cw / 2, cy], [cx + cw, cy],
            [cx + cw, cy + ch / 2], [cx + cw, cy + ch],
            [cx + cw / 2, cy + ch], [cx, cy + ch], [cx, cy + ch / 2]
        ];
        handles.forEach(([hx, hy]) => {
            ctx.fillStyle = "#ffffff";
            ctx.strokeStyle = "#1f6fbe";
            ctx.lineWidth = 2;
            ctx.beginPath();
            ctx.rect(hx - 6, hy - 6, 12, 12);
            ctx.fill();
            ctx.stroke();
        });
    }

    function attachEditorListeners() {
        disposeEditorListeners();
        if (!state.previewCanvasId) return;
        const canvas = document.getElementById(state.previewCanvasId);
        if (!canvas) return;

        let dragMode = null;
        let startPt = null;
        let startCrop = null;

        function getCanvasPoint(ev) {
            const r = canvas.getBoundingClientRect();
            const scaleX = canvas.width / Math.max(1, r.width);
            const scaleY = canvas.height / Math.max(1, r.height);
            return {
                x: (ev.clientX - r.left) * scaleX,
                y: (ev.clientY - r.top) * scaleY
            };
        }

        function hitTest(pt, box) {
            const cx = box.drawX + (state.crop.left / 100) * box.drawW;
            const cy = box.drawY + (state.crop.top / 100) * box.drawH;
            const cw = (state.crop.width / 100) * box.drawW;
            const ch = (state.crop.height / 100) * box.drawH;
            const r = 14;

            const nearL = Math.abs(pt.x - cx) <= r;
            const nearR = Math.abs(pt.x - (cx + cw)) <= r;
            const nearT = Math.abs(pt.y - cy) <= r;
            const nearB = Math.abs(pt.y - (cy + ch)) <= r;
            const inX = pt.x >= cx - r && pt.x <= cx + cw + r;
            const inY = pt.y >= cy - r && pt.y <= cy + ch + r;

            if (nearL && nearT) return "nw";
            if (nearR && nearT) return "ne";
            if (nearR && nearB) return "se";
            if (nearL && nearB) return "sw";
            if (nearT && inX) return "n";
            if (nearB && inX) return "s";
            if (nearL && inY) return "w";
            if (nearR && inY) return "e";
            if (pt.x >= cx && pt.x <= cx + cw && pt.y >= cy && pt.y <= cy + ch) return "move";
            return null;
        }

        function onPointerDown(ev) {
            const box = computeImagePlacement(canvas);
            if (!box) return;
            const pt = getCanvasPoint(ev);
            const mode = hitTest(pt, box);
            if (!mode) return;

            ev.preventDefault();
            canvas.setPointerCapture(ev.pointerId);
            dragMode = mode;
            startPt = pt;
            startCrop = { ...state.crop };
        }

        function onPointerMove(ev) {
            const box = computeImagePlacement(canvas);
            if (!box) return;
            const pt = getCanvasPoint(ev);

            if (!dragMode) {
                const hover = hitTest(pt, box);
                canvas.style.cursor = hover === "nw" || hover === "se" ? "nwse-resize"
                    : hover === "ne" || hover === "sw" ? "nesw-resize"
                    : hover === "n" || hover === "s" ? "ns-resize"
                    : hover === "e" || hover === "w" ? "ew-resize"
                    : hover === "move" ? "move" : "default";
                return;
            }

            ev.preventDefault();
            const dxPct = ((pt.x - startPt.x) / Math.max(1, box.drawW)) * 100;
            const dyPct = ((pt.y - startPt.y) / Math.max(1, box.drawH)) * 100;
            const minSize = 8;

            let l = startCrop.left;
            let t = startCrop.top;
            let r = startCrop.left + startCrop.width;
            let b = startCrop.top + startCrop.height;

            if (dragMode === "move") {
                const w = startCrop.width;
                const h = startCrop.height;
                l = Math.max(0, Math.min(100 - w, l + dxPct));
                t = Math.max(0, Math.min(100 - h, t + dyPct));
                r = l + w;
                b = t + h;
            } else {
                if (dragMode.includes("w")) l = Math.max(0, Math.min(r - minSize, l + dxPct));
                if (dragMode.includes("e")) r = Math.min(100, Math.max(l + minSize, r + dxPct));
                if (dragMode.includes("n")) t = Math.max(0, Math.min(b - minSize, t + dyPct));
                if (dragMode.includes("s")) b = Math.min(100, Math.max(t + minSize, b + dyPct));
            }

            state.crop = { left: l, top: t, width: r - l, height: b - t };
            drawEditorCanvas();
        }

        function onPointerUp(ev) {
            if (!dragMode) return;
            dragMode = null;
            try { canvas.releasePointerCapture(ev.pointerId); } catch { /* ignore */ }
            notifyCropChanged();
        }

        function onResize() {
            drawEditorCanvas();
        }

        canvas.addEventListener("pointerdown", onPointerDown);
        canvas.addEventListener("pointermove", onPointerMove);
        canvas.addEventListener("pointerup", onPointerUp);
        canvas.addEventListener("pointercancel", onPointerUp);
        window.addEventListener("resize", onResize);

        state.cleanupPointer = () => {
            canvas.removeEventListener("pointerdown", onPointerDown);
            canvas.removeEventListener("pointermove", onPointerMove);
            canvas.removeEventListener("pointerup", onPointerUp);
            canvas.removeEventListener("pointercancel", onPointerUp);
            window.removeEventListener("resize", onResize);
        };
    }

    function notifyCropChanged() {
        if (state.dotnetRef) {
            state.dotnetRef.invokeMethodAsync("OnPlanTransformChanged", getTransformState()).catch(() => { /* ignore */ });
        }
    }

    function disposeEditorListeners() {
        if (state.cleanupPointer) {
            state.cleanupPointer();
            state.cleanupPointer = null;
        }
    }

    async function dispose() {
        disposeEditorListeners();
        if (state.pdfDoc) {
            try { await state.pdfDoc.destroy(); } catch { /* ignore */ }
            state.pdfDoc = null;
        }
        state.file = null;
        state.sourceCanvas = null;
        state.rotatedCanvas = null;
        state.dotnetRef = null;
    }

    function round2(v) {
        return Math.round(v * 100) / 100;
    }

    window.gebaeudePlanEditor = {
        loadFromFileInput,
        selectPdfPage,
        loadExistingPlanUrl,
        rotate,
        resetCrop,
        getTransformState,
        uploadPreparedPlan,
        uploadMarkerPhotoFromInput,
        redraw: drawEditorCanvas,
        dispose
    };
})();
