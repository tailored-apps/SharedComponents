/*
 * Full-window viewer for the Mermaid diagrams: wheel or pinch to zoom, drag to move.
 *
 * Zensical draws a diagram into a closed shadow root, so its SVG cannot be read or copied from here. The viewer therefore
 * moves the element that holds it into a dialog, transforms that element, and puts it back when the dialog closes.
 */
(() => {
  "use strict";

  const TEXT = {
    en: {
      open: "Open the diagram full screen",
      viewer: "Diagram",
      zoomIn: "Zoom in (+)",
      zoomOut: "Zoom out (-)",
      fit: "Fit to the window (0)",
      fullscreen: "Full screen (F)",
      close: "Close (Esc)",
      hint: "Wheel or pinch to zoom, drag to move",
    },
    pl: {
      open: "Otwórz diagram na pełnym ekranie",
      viewer: "Diagram",
      zoomIn: "Powiększ (+)",
      zoomOut: "Pomniejsz (-)",
      fit: "Dopasuj do okna (0)",
      fullscreen: "Pełny ekran (F)",
      close: "Zamknij (Esc)",
      hint: "Kółko myszy lub dwa palce: powiększenie, przeciąganie: przesuwanie",
    },
  };
  const text = TEXT[document.documentElement.lang] || TEXT.en;

  // Icons: Lucide (ISC licence)
  const ICONS = {
    expand: '<path d="M8 3H5a2 2 0 0 0-2 2v3m18 0V5a2 2 0 0 0-2-2h-3m0 18h3a2 2 0 0 0 2-2v-3M3 16v3a2 2 0 0 0 2 2h3"/>',
    plus: '<path d="M5 12h14M12 5v14"/>',
    minus: '<path d="M5 12h14"/>',
    fit: '<path d="M3 7V5a2 2 0 0 1 2-2h2m10 0h2a2 2 0 0 1 2 2v2m0 10v2a2 2 0 0 1-2 2h-2M7 21H5a2 2 0 0 1-2-2v-2"/><rect width="10" height="8" x="7" y="8" rx="1"/>',
    close: '<path d="M18 6 6 18M6 6l12 12"/>',
  };

  const MIN_SCALE = 0.1;
  const MAX_SCALE = 10;
  const MAX_FIT = 2; // a small diagram is not blown up to the whole window
  const STEP = 1.25;
  const PADDING = 32;
  const KEEP_VISIBLE = 64; // pixels of the diagram that always stay in the window

  const clamp = (value, low, high) => Math.min(Math.max(value, low), high);

  function button(icon, label, onClick) {
    const element = document.createElement("button");
    element.type = "button";
    element.className = "diagram-button";
    element.title = label;
    element.setAttribute("aria-label", label);
    element.innerHTML = `<svg viewBox="0 0 24 24" aria-hidden="true">${ICONS[icon]}</svg>`;
    element.addEventListener("click", onClick);
    return element;
  }

  let viewer;

  function createViewer() {
    const dialog = document.createElement("dialog");
    dialog.className = "diagram-viewer md-typeset";
    dialog.setAttribute("aria-label", text.viewer);

    // The panel, not the dialog, goes full screen: the Fullscreen API refuses a <dialog>.
    const panel = document.createElement("div");
    panel.className = "diagram-viewer__panel";
    const stage = document.createElement("div");
    stage.className = "diagram-viewer__stage";
    const toolbar = document.createElement("div");
    toolbar.className = "diagram-viewer__toolbar";
    const level = document.createElement("output");
    level.className = "diagram-viewer__level";
    const hint = document.createElement("div");
    hint.className = "diagram-viewer__hint";
    hint.textContent = text.hint;

    let host; // the element with the diagram
    let home; // its place on the page
    let size; // its natural size
    let fitted; // false once the reader has zoomed or moved
    let x = 0;
    let y = 0;
    let scale = 1;
    const pointers = new Map();

    function render() {
      x = clamp(x, KEEP_VISIBLE - size.width * scale, stage.clientWidth - KEEP_VISIBLE);
      y = clamp(y, KEEP_VISIBLE - size.height * scale, stage.clientHeight - KEEP_VISIBLE);
      host.style.transform = `translate(${x}px, ${y}px) scale(${scale})`;
      level.textContent = `${Math.round(scale * 100)}%`;
    }

    function fit() {
      scale = clamp(
        Math.min((stage.clientWidth - 2 * PADDING) / size.width, (stage.clientHeight - 2 * PADDING) / size.height),
        MIN_SCALE,
        MAX_FIT,
      );
      x = (stage.clientWidth - size.width * scale) / 2;
      y = (stage.clientHeight - size.height * scale) / 2;
      fitted = true;
      render();
    }

    /** Zooms by a factor; the point (px, py) of the stage stays where it is. */
    function zoom(factor, px = stage.clientWidth / 2, py = stage.clientHeight / 2) {
      const next = clamp(scale * factor, MIN_SCALE, MAX_SCALE);
      x = px - ((px - x) * next) / scale;
      y = py - ((py - y) * next) / scale;
      scale = next;
      fitted = false;
      render();
    }

    function move(dx, dy) {
      x += dx;
      y += dy;
      fitted = false;
      render();
    }

    function toggleFullscreen() {
      const change = document.fullscreenElement ? document.exitFullscreen() : panel.requestFullscreen();
      change.catch(() => {}); // refused by the browser: the viewer still fills the window
    }

    /**
     * The SVG is as wide as its parent, up to its natural width. The heights at two small widths give its proportions,
     * the height without a limit gives the natural size.
     */
    function measure() {
      const heightAt = (width) => {
        host.style.width = `${width}px`;
        return host.getBoundingClientRect().height;
      };
      const [low, high, natural] = [heightAt(50), heightAt(150), heightAt(10000)];
      const ratio = (high - low) / 100;
      const extra = low - 50 * ratio;
      const width = ratio > 0 ? Math.ceil((natural - extra) / ratio) : 1000;
      return { width, height: heightAt(width) };
    }

    function open(diagram) {
      if (dialog.open) return;
      host = diagram;
      home = host.parentElement;
      home.style.height = `${home.offsetHeight}px`; // the page must not jump while the diagram is away
      stage.append(host);
      dialog.showModal();
      size = measure();
      fit();
    }

    function restore() {
      if (document.fullscreenElement) document.exitFullscreen().catch(() => {});
      pointers.clear();
      stage.classList.remove("diagram-viewer__stage--grabbing");
      host.removeAttribute("style");
      home.prepend(host);
      home.style.height = "";
      host = home = undefined;
    }

    stage.addEventListener(
      "wheel",
      (event) => {
        event.preventDefault();
        const unit = event.deltaMode === WheelEvent.DOM_DELTA_LINE ? 16 : event.deltaMode === WheelEvent.DOM_DELTA_PAGE ? 400 : 1;
        const speed = event.ctrlKey ? 0.01 : 0.0015; // a trackpad pinch arrives as ctrl + small deltas
        const box = stage.getBoundingClientRect();
        zoom(Math.exp(clamp(-event.deltaY * unit * speed, -0.5, 0.5)), event.clientX - box.left, event.clientY - box.top);
      },
      { passive: false },
    );

    stage.addEventListener("pointerdown", (event) => {
      if (event.button !== 0) return;
      event.preventDefault();
      stage.setPointerCapture(event.pointerId);
      pointers.set(event.pointerId, { x: event.clientX, y: event.clientY });
      stage.classList.add("diagram-viewer__stage--grabbing");
    });

    stage.addEventListener("pointermove", (event) => {
      const last = pointers.get(event.pointerId);
      if (!last) return;
      const now = { x: event.clientX, y: event.clientY };
      pointers.set(event.pointerId, now);
      if (pointers.size === 1) {
        move(now.x - last.x, now.y - last.y);
      } else if (pointers.size === 2) {
        const other = [...pointers].find(([id]) => id !== event.pointerId)[1];
        const before = Math.hypot(last.x - other.x, last.y - other.y);
        const after = Math.hypot(now.x - other.x, now.y - other.y);
        const box = stage.getBoundingClientRect();
        move((now.x - last.x) / 2, (now.y - last.y) / 2);
        if (before > 0 && after > 0) zoom(after / before, (now.x + other.x) / 2 - box.left, (now.y + other.y) / 2 - box.top);
      }
    });

    const release = (event) => {
      pointers.delete(event.pointerId);
      if (pointers.size === 0) stage.classList.remove("diagram-viewer__stage--grabbing");
    };
    stage.addEventListener("pointerup", release);
    stage.addEventListener("pointercancel", release);

    const KEYS = {
      "+": () => zoom(STEP),
      "=": () => zoom(STEP),
      "-": () => zoom(1 / STEP),
      0: fit,
      f: toggleFullscreen,
      ArrowLeft: () => move(60, 0),
      ArrowRight: () => move(-60, 0),
      ArrowUp: () => move(0, 60),
      ArrowDown: () => move(0, -60),
    };
    dialog.addEventListener("keydown", (event) => {
      event.stopPropagation(); // the theme has shortcuts of its own (search, next page)
      const action = KEYS[event.key.length === 1 ? event.key.toLowerCase() : event.key];
      if (!action || event.ctrlKey || event.metaKey || event.altKey) return;
      event.preventDefault();
      action();
    });

    dialog.addEventListener("close", restore);
    new ResizeObserver(() => {
      if (host && size) fitted ? fit() : render();
    }).observe(stage);

    toolbar.append(
      button("minus", text.zoomOut, () => zoom(1 / STEP)),
      level,
      button("plus", text.zoomIn, () => zoom(STEP)),
      button("fit", text.fit, fit),
    );
    if (document.fullscreenEnabled) toolbar.append(button("expand", text.fullscreen, toggleFullscreen));
    toolbar.append(button("close", text.close, () => dialog.close()));
    panel.append(stage, toolbar, hint);
    dialog.append(panel);
    document.body.append(dialog);
    return { open };
  }

  /** Puts a rendered diagram in a frame with the button that opens the viewer. */
  function enhance(host) {
    if (host.closest(".diagram, .diagram-viewer")) return;
    const frame = document.createElement("div");
    frame.className = "diagram";
    host.replaceWith(frame);
    const open = () => (viewer ??= createViewer()).open(host);
    host.addEventListener("click", () => {
      // Inside the viewer a click is the end of a drag; on the page it may be the end of a text selection.
      if (frame.contains(host) && !String(getSelection())) open();
    });
    const opener = button("expand", text.open, open);
    opener.classList.add("diagram__open");
    frame.append(host, opener);
  }

  // The theme draws the diagrams after this script has run, each one replacing its <pre class="mermaid">.
  const scan = () => document.querySelectorAll("div.mermaid").forEach(enhance);
  new MutationObserver(scan).observe(document.body, { childList: true, subtree: true });
  scan();
})();
