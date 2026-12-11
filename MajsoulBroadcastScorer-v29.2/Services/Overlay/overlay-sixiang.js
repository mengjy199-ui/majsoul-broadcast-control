    const sixiangPointsFormat = new Intl.NumberFormat('zh-CN', {
      signDisplay: 'exceptZero', minimumFractionDigits: 1, maximumFractionDigits: 1, useGrouping: false
    });
    const sixiangModes = {
      GamePoints: { value: player => player.sixiangGamePoints, label: '本场', unit: 'pt' },
      TotalPoints: { value: player => player.sixiangTotalPoints, label: '累计', unit: 'pt' },
      Score: { value: player => player.score, label: '点棒' },
      GameDelta: { value: player => (player.score - 25000) / 1000, label: '本场' },
      TotalDelta: { value: player => player.frierenFourCumulative, label: '累计' }
    };
    const sixiangCards = [];
    const sixiangList = document.getElementById('sixiang-list');

    function createSixiangCard() {
      const card = document.createElement('article');
      card.className = 'lp-card';
      card.innerHTML = `
        <div class="lp-card-inner">
          <img class="lp-portrait" alt=""><div class="lp-scrim"></div><div class="lp-wind"></div>
          <div class="lp-info">
            <div class="lp-name"></div>
            <div class="lp-primary"><span class="lp-value"></span><span class="lp-unit"></span></div>
            <div class="lp-secondary"><span class="lp-label"></span><span class="lp-value"></span></div>
          </div>
        </div>`;
      const image = card.querySelector('img');
      image.addEventListener('load', () => {
        if (!image.hasAttribute('src') || !image.naturalHeight) return;
        const wide = image.naturalWidth / image.naturalHeight >= 266 / 166;
        image.style.width = wide ? 'auto' : '100%';
        image.style.height = wide ? '100%' : 'auto';
        image.classList.add('loaded');
      });
      image.addEventListener('error', () => image.classList.remove('loaded'));
      sixiangList.append(card);
      return { card, image, name: card.querySelector('.lp-name'), wind: card.querySelector('.lp-wind'),
        main: { node: card.querySelector('.lp-primary') }, sub: { node: card.querySelector('.lp-secondary') } };
    }

    function updateSixiangNumber(row, mode, player) {
      const spec = sixiangModes[mode];
      const value = spec?.value(player);
      const target = Number.isFinite(value) ? value : null;
      if (row.mode === mode && row.target === target) return;
      cancelAnimationFrame(row.frame);
      const from = row.mode === mode ? row.current : null;
      row.mode = mode;
      row.target = target;
      row.node.hidden = !spec;
      if (!spec) {
        row.current = null;
        return;
      }
      const label = row.node.querySelector('.lp-label');
      if (label) label.textContent = spec.label;
      const unit = row.node.querySelector('.lp-unit');
      if (unit) unit.textContent = target === null ? '' : spec.unit || '';
      const content = row.node.querySelector('.lp-value');
      row.node.classList.toggle('gold', mode === 'Score' || target > 0);
      const show = number => {
        row.current = number;
        content.textContent = number === null ? '—'
          : mode === 'Score' ? String(Math.round(number)) : sixiangPointsFormat.format(number);
      };
      if (from == null || target === null || matchMedia('(prefers-reduced-motion: reduce)').matches) {
        show(target);
        return;
      }
      const start = performance.now();
      const tick = now => {
        const progress = Math.min(1, (now - start) / 500);
        show(from + (target - from) * (1 - (1 - progress) ** 3));
        if (progress < 1) row.frame = requestAnimationFrame(tick);
      };
      row.frame = requestAnimationFrame(tick);
    }

    function renderSixiang(state) {
      const players = state.players.length === 4 ? state.players : [];
      for (let seat = 0; seat < 4; seat++) {
        const slot = sixiangCards[seat] ??= createSixiangCard();
        const player = players.find(player => player.seat === seat);
        slot.card.hidden = !player;
        if (!player) continue;
        slot.name.textContent = player.nickname || '待定选手';
        slot.wind.textContent = player.wind === '东' ? '東' : player.wind;
        slot.wind.classList.toggle('east', player.wind === '东' || player.wind === '東');
        const image = slot.image;
        const portrait = player.sixiangPortrait;
        const scale = Number.isFinite(portrait?.scale) ? portrait.scale : 1;
        const offsetX = Number.isFinite(portrait?.posX) ? portrait.posX : 0;
        const offsetY = Number.isFinite(portrait?.posY) ? portrait.posY : 0;
        image.style.transform = `scale(${scale}) translate(${-50 + offsetX}%, ${-50 + offsetY}%)`;
        image.dataset.visible = String(portrait?.hasImage === true);
        if (portrait?.hasImage) {
          const source = `/asset/sixiang-portrait-${seat}?v=${portrait.version || 0}`;
          if (image.getAttribute('src') !== source) {
            image.classList.remove('loaded');
            image.src = source;
          }
        } else {
          image.removeAttribute('src');
          image.classList.remove('loaded');
        }
        updateSixiangNumber(slot.main, state.sixiangPrimary || 'GamePoints', player);
        updateSixiangNumber(slot.sub, state.sixiangSecondary || 'TotalPoints', player);
      }
    }
