    function place(element, layout) {
      element.style.left = `${layout.x || 0}px`;
      element.style.top = `${layout.y || 0}px`;
      element.style.width = `${layout.width || 1}px`;
      element.style.height = `${layout.height || 1}px`;
    }

    function placeFromState(element, layout) {
      const dragState = element.dataset.dragState;
      if (dragState === 'active') return;
      if (dragState === 'pending') {
        const serverX = Number(layout.x || 0);
        const serverY = Number(layout.y || 0);
        const targetX = Number(element.dataset.dragX || 0);
        const targetY = Number(element.dataset.dragY || 0);
        const saved = Math.abs(serverX - targetX) < 0.5 && Math.abs(serverY - targetY) < 0.5;
        const timedOut = Date.now() > Number(element.dataset.dragUntil || 0);
        if (!saved && !timedOut) return;
        delete element.dataset.dragState;
        delete element.dataset.dragX;
        delete element.dataset.dragY;
        delete element.dataset.dragUntil;
      }
      place(element, layout);
    }

    function signed(value) {
      const number = Number(value || 0);
      const sign = number >= 0 ? '+' : '-';
      const absolute = Math.abs(number).toFixed(1);
      return `${sign}${absolute}`;
    }

    function fitName(element, value) {
      const text = value || '';
      element.textContent = text;
      element.title = text;
      element.classList.remove('wrapped-name');
      let size = stage.classList.contains('brand-avatar') ? 27 : stage.classList.contains('vertical-avatar') ? 30 : 28;
      element.style.fontSize = `${size}px`;
      if (stage.classList.contains('brand-avatar')) {
        while (element.scrollWidth > element.clientWidth && size > 20) {
          size -= 1;
          element.style.fontSize = `${size}px`;
        }
        if (element.scrollWidth > element.clientWidth) {
          element.classList.add('wrapped-name');
          while ((element.scrollWidth > element.clientWidth || element.scrollHeight > element.clientHeight) && size > 10) {
            size -= 1;
            element.style.fontSize = `${size}px`;
          }
        }
        return;
      }
      while (element.scrollWidth > element.clientWidth && size > 10) {
        size -= 1;
        element.style.fontSize = `${size}px`;
      }
    }

    function fitTeam(element, value) {
      const text = value || '未设置队伍';
      element.textContent = text;
      element.title = text;
      element.style.fontSize = '';
      let size = Number.parseFloat(getComputedStyle(element).fontSize);
      while (element.scrollWidth > element.clientWidth && size > 11) {
        size -= 1;
        element.style.fontSize = `${size}px`;
      }
    }

    function fitScore(element, valueElement, value) {
      const verticalAvatar = stage.classList.contains('vertical-avatar');
      const text = verticalAvatar
        ? String(Math.trunc(Number(value || 0)))
        : Number(value || 0).toLocaleString('zh-CN');
      valueElement.textContent = text;
      let size = verticalAvatar ? 48 : 38;
      element.style.fontSize = `${size}px`;
      while (valueElement.scrollWidth > element.clientWidth && size > 18) {
        size -= 1;
        element.style.fontSize = `${size}px`;
      }
    }

    function fitTotal(element, valueElement) {
      const verticalAvatar = stage.classList.contains('vertical-avatar');
      let size = stage.classList.contains('brand-avatar') ? 43 : verticalAvatar ? 46 : 29;
      element.style.fontSize = `${size}px`;
      while (valueElement.scrollWidth > element.clientWidth && size > 16) {
        size -= 1;
        element.style.fontSize = `${size}px`;
      }
    }

    function renderTotal(valueElement, value) {
      const number = document.createElement('span');
      number.textContent = signed(value);
      const unit = document.createElement('span');
      unit.className = 'point-unit';
      unit.textContent = 'pt';
      valueElement.replaceChildren(number, unit);
    }

    function transitionNumber(container, current, previousValue, nextValue, render, fit) {
      const numeric = Number(nextValue || 0);
      if (previousValue !== null && numeric === previousValue) {
        render(current, numeric);
        fit();
        return numeric;
      }

      const previousNode = previousValue === null ? null : current.cloneNode(true);
      container.querySelectorAll('.number-previous').forEach(node => node.remove());
      current.getAnimations().forEach(animation => animation.cancel());
      container.getAnimations().forEach(animation => animation.cancel());
      render(current, numeric);
      fit();

      if (previousNode === null || matchMedia('(prefers-reduced-motion: reduce)').matches)
        return numeric;

      previousNode.className = 'number-previous';
      container.append(previousNode);
      current.animate([
        { opacity: 0, transform: 'translateY(18px)' },
        { opacity: 1, transform: 'translateY(0)' }
      ], { duration: 400, easing: 'cubic-bezier(.2,.8,.2,1)' });
      const leaving = previousNode.animate([
        { opacity: 1, transform: 'translateY(0)' },
        { opacity: 0, transform: 'translateY(-18px)' }
      ], { duration: 400, easing: 'cubic-bezier(.2,.8,.2,1)' });
      leaving.finished.then(() => previousNode.remove(), () => previousNode.remove());

      const glow = numeric > previousValue ? 'rgba(83,255,150,.96)' : 'rgba(255,70,92,.96)';
      container.animate([
        { filter: 'none' },
        { filter: `drop-shadow(0 0 13px ${glow})`, offset: .42 },
        { filter: 'none' }
      ], { duration: 560, easing: 'ease-out' });
      return numeric;
    }

    let isRehearsal = false;
    function enableDrag(element, kind) {
      let start = null;
      element.addEventListener('pointerdown', event => {
        if (!previewMode || isRehearsal || element.style.display === 'none') return;
        const rect = stage.getBoundingClientRect();
        const scale = rect.width / 1920 || 1;
        start = {
          pointerX: event.clientX,
          pointerY: event.clientY,
          x: parseFloat(element.style.left) || 0,
          y: parseFloat(element.style.top) || 0,
          scale
        };
        element.dataset.dragState = 'active';
        element.setPointerCapture(event.pointerId);
        event.preventDefault();
      });
      element.addEventListener('pointermove', event => {
        if (isRehearsal || !start || !element.hasPointerCapture(event.pointerId)) return;
        const width = parseFloat(element.style.width) || 1;
        const height = parseFloat(element.style.height) || 1;
        const x = Math.max(0, Math.min(1920 - width, start.x + (event.clientX - start.pointerX) / start.scale));
        const y = Math.max(0, Math.min(1080 - height, start.y + (event.clientY - start.pointerY) / start.scale));
        element.style.left = `${x}px`;
        element.style.top = `${y}px`;
      });
      const finish = event => {
        if (!start) return;
        if (element.hasPointerCapture(event.pointerId)) element.releasePointerCapture(event.pointerId);
        start = null;
        if (isRehearsal) {
          delete element.dataset.dragState;
          return;
        }
        const x = parseFloat(element.style.left) || 0;
        const y = parseFloat(element.style.top) || 0;
        element.dataset.dragState = 'pending';
        element.dataset.dragX = String(x);
        element.dataset.dragY = String(y);
        element.dataset.dragUntil = String(Date.now() + 2000);
        window.chrome?.webview?.postMessage({
          type: 'asset-moved',
          kind,
          x,
          y
        });
      };
      element.addEventListener('pointerup', finish);
      element.addEventListener('pointercancel', finish);
    }
    enableDrag(logo, 'logo');
    enableDrag(bottomLeft, 'bottom-left');

    let lastRevision = -1;
