// Télécommande (chargé seulement sur une télé, voir index.html) : ce que la navigation aux flèches de la WebView ne
// sait pas faire.
(() => {
  const FOCUSABLE = 'a[href], button:not(:disabled), input:not(:disabled), select:not(:disabled), textarea:not(:disabled)';
  const isSlider = (el) => el instanceof HTMLInputElement && el.type === 'range';

  const visible = (el) => {
    const r = el.getBoundingClientRect();
    return r.width > 0 && r.height > 0 && r.bottom > 0 && r.top < innerHeight && r.right > 0 && r.left < innerWidth
      && getComputedStyle(el).visibility !== 'hidden';
  };

  // Partie réellement affichée : une pochette qui dépasse sous le lecteur, dans la page qui défile, s'arrête au bord.
  const shownBox = (el) => {
    let { left, top, right, bottom } = el.getBoundingClientRect();
    for (let p = el.parentElement; p && p !== document.body; p = p.parentElement) {
      if (getComputedStyle(p).overflowY === 'visible') continue;
      const c = p.getBoundingClientRect();
      [left, top, right, bottom] = [Math.max(left, c.left), Math.max(top, c.top), Math.min(right, c.right), Math.min(bottom, c.bottom)];
    }
    return { left, top, right, bottom };
  };

  // L'élément visible le plus proche au-dessus (direction -1) ou en dessous (1).
  const nearest = (from, direction) => {
    const a = from.getBoundingClientRect();
    let best = null;
    let bestScore = Infinity;
    for (const el of document.querySelectorAll(FOCUSABLE)) {
      if (el === from || !visible(el)) continue;
      const b = shownBox(el);
      if (b.right <= b.left || b.bottom <= b.top) continue;
      // Recouvert par autre chose (lecteur plein écran, fenêtre) : on ne l'atteint pas.
      const top = document.elementFromPoint(Math.min(innerWidth - 1, Math.max(0, (b.left + b.right) / 2)), Math.min(innerHeight - 1, Math.max(0, (b.top + b.bottom) / 2)));
      if (!top || !(el.contains(top) || top.contains(el))) continue;
      const dy = direction < 0 ? a.top - b.bottom : b.top - a.bottom;
      if (dy < -4) continue;
      const dx = Math.max(0, b.left - a.right, a.left - b.right);
      const center = Math.abs((a.left + a.right) / 2 - (b.left + b.right) / 2);
      const score = dy + dx * 2 + center * 0.1;
      if (score < bestScore) [best, bestScore] = [el, score];
    }
    return best;
  };

  // Barre de temps : avance et recul de 10 s, appliqués quand on relâche (une suite d'appuis ne fait qu'un saut).
  const SEEK_SECONDS = 10;
  let seeking = null;
  const seek = (el, direction) => {
    if (seeking) clearTimeout(seeking.timer);
    if (!seeking || seeking.el !== el) seeking = { el, value: Number(el.value) };
    seeking.value = Math.min(Number(el.max), Math.max(Number(el.min), seeking.value + direction * SEEK_SECONDS));
    el.value = seeking.value;
    el.dispatchEvent(new Event('input', { bubbles: true }));
    seeking.timer = setTimeout(() => {
      const { value } = seeking;
      seeking = null;
      el.value = value;
      el.dispatchEvent(new Event('change', { bubbles: true }));
    }, 400);
  };

  document.addEventListener('keydown', (e) => {
    if (!isSlider(e.target)) return;
    if (e.key === 'ArrowUp' || e.key === 'ArrowDown') {
      // Sinon le curseur garde les flèches pour changer de valeur, et on ne peut plus en sortir.
      e.preventDefault();
      nearest(e.target, e.key === 'ArrowUp' ? -1 : 1)?.focus();
    } else if (e.target.step === 'any' && (e.key === 'ArrowLeft' || e.key === 'ArrowRight')) {
      e.preventDefault();
      seek(e.target, e.key === 'ArrowLeft' ? -1 : 1);
    }
  }, true);

  // Touche Retour (voir MainActivity) : ferme ce qui est ouvert, sinon page précédente, sinon menu. Sur le menu de
  // l'accueil, rien à faire ici (false) : l'appli passe en arrière-plan.
  const CLOSE = ['.modal-header .icon-btn', '.menu-backdrop', '.vis-close', '.search-overlay-close', '.now-playing .icon-btn'];
  window.sonnuageTvBack = () => {
    for (const selector of CLOSE) {
      const buttons = [...document.querySelectorAll(selector)];
      if (buttons.length === 0) continue;
      // Une fenêtre ouverte depuis une autre : la dernière est au-dessus.
      (selector.startsWith('.modal') ? buttons.at(-1) : buttons[0]).click();
      return true;
    }
    const menu = [...document.querySelectorAll('.sidebar a.nav-item')].filter(visible);
    if (menu.length === 0) return false;
    if (location.pathname !== '/') {
      if (history.state?._index > 0) history.back();
      else menu[0].click();
      return true;
    }
    if (document.activeElement?.closest('.sidebar')) return false;
    (menu.find((a) => a.classList.contains('active')) ?? menu[0]).focus();
    return true;
  };
})();
