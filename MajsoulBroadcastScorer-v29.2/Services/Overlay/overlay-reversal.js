    function makeOpponentRow() {
      const root = document.createElement('div'); root.className = 'gap-defense-row';
      const avatarShell = document.createElement('div'); avatarShell.className = 'gap-defense-avatar';
      const avatar = document.createElement('img'); avatar.alt = '';
      const avatarFrame = document.createElement('img'); avatarFrame.className = 'avatar-frame'; avatarFrame.alt = '';
      const fallback = document.createElement('span'); fallback.className = 'gap-avatar-fallback';
      avatarShell.append(avatar, fallback, avatarFrame);
      const name = document.createElement('div'); name.className = 'gap-defense-name';
      const ron = makeOpponentLine('荣和');
      ron.root.classList.add('ron-line');
      const drop = makeOpponentLine('放铳');
      drop.root.classList.add('drop-line');
      root.append(avatarShell, name, ron.root, drop.root);
      return { root, avatarShell, avatar, avatarFrame, fallback, name, ron, drop };
    }

    function makeGapCard() {
      const root = document.createElement('article'); root.className = 'gap-card';
      const rank = document.createElement('div'); rank.className = 'gap-rank';
      const avatarShell = document.createElement('div'); avatarShell.className = 'gap-self-avatar';
      const avatar = document.createElement('img'); avatar.alt = '';
      const avatarFrame = document.createElement('img'); avatarFrame.className = 'avatar-frame'; avatarFrame.alt = '';
      const avatarFallback = document.createElement('span'); avatarFallback.className = 'gap-avatar-fallback';
      avatarShell.append(avatar, avatarFallback, avatarFrame);
      const name = document.createElement('div'); name.className = 'gap-name';
      const score = document.createElement('div'); score.className = 'gap-score';
      const points = document.createElement('div'); points.className = 'gap-points';
      const pointMini = document.createElement('div'); pointMini.className = 'gap-point-mini';
      const start = document.createElement('div'); start.innerHTML = '<span>START</span><strong></strong>';
      const game = document.createElement('div'); game.innerHTML = '<span>GAME</span><strong></strong>';
      pointMini.append(start, game);
      const pointTotal = document.createElement('div'); pointTotal.className = 'gap-point-total';
      const pointTotalValue = document.createElement('strong');
      pointTotal.append(pointTotalValue);
      points.append(pointMini, pointTotal);
      const target = document.createElement('div'); target.className = 'gap-target';
      const tsumo = document.createElement('div'); tsumo.className = 'gap-tsumo';
      const tsumoLabel = document.createElement('span'); tsumoLabel.textContent = '自摸';
      const tsumoValue = document.createElement('strong');
      tsumo.append(tsumoLabel, tsumoValue);
      const defenseList = document.createElement('div'); defenseList.className = 'gap-defense-list';
      const defenseRows = [makeOpponentRow(), makeOpponentRow(), makeOpponentRow()];
      defenseRows.forEach(row => defenseList.append(row.root));
      const waiting = document.createElement('div'); waiting.className = 'gap-waiting'; waiting.textContent = '等待观战数据';
      root.append(rank, avatarShell, name, score, points, target, tsumo, defenseList, waiting);
      gapPanel.append(root);
      return { root, rank, avatar, avatarFrame, avatarFallback, avatarShell, name, score, points, startValue: start.querySelector('strong'), gameValue: game.querySelector('strong'), totalValue: pointTotalValue, target, tsumo, tsumoValue, defenseList, defenseRows, waiting };
    }
    gapNodes = makeGapCard();

    function createReversalView() {
      const list = sixiangReversalPanel.querySelector('.opp-list');
      const rows = Array.from({ length: 3 }, () => {
        const band = document.createElement('article');
        band.className = 'opp-band';
        band.innerHTML = `
          <div class="opp-art-layer"><img alt="" hidden><div class="opp-art-fallback"></div></div>
          <div class="opp-scrim"></div>
          <div class="opp-content">
            <div class="opp-name"></div>
            <div class="opp-conds">
              <div class="cond-line"><span class="cond-lbl">荣和</span><span class="cond-num"></span></div>
              <div class="cond-line"><span class="cond-lbl">放铳</span><span class="cond-num"></span></div>
            </div>
          </div>`;
        const image = band.querySelector('img');
        const fallback = band.querySelector('.opp-art-fallback');
        image.addEventListener('error', () => { image.hidden = true; fallback.hidden = false; });
        list.append(band);
        return {
          band, image, fallback, name: band.querySelector('.opp-name'),
          conditions: band.querySelectorAll('.cond-line')
        };
      });
      const hero = sixiangReversalPanel.querySelector('.hero-portrait');
      hero.addEventListener('error', () => { hero.hidden = true; });
      return {
        rows, hero, name: sixiangReversalPanel.querySelector('.player-name'), body: sixiangReversalPanel.querySelector('.rev-body'),
        target: sixiangReversalPanel.querySelector('.goal-text'), tsumo: sixiangReversalPanel.querySelector('.tsumo-val'),
        waiting: sixiangReversalPanel.querySelector('.rev-waiting')
      };
    }

    function applyAsset(element, hasImage, url, version) {
      if (!hasImage) { element.style.display = 'none'; element.removeAttribute('src'); return; }
      const next = `${url}?v=${version || 0}`;
      if (element.getAttribute('src') !== next) element.src = next;
      element.style.display = 'block';
    }

    function applyAvatarFrame(frame, shell, player) {
      const mode = player && player.avatarFrameMode || 'default';
      const hasCustom = (mode === 'custom' || mode === 'mint') && player && player.hasAvatarFrame;
      frame.style.maskImage = mode === 'mint' ? 'radial-gradient(circle closest-side, transparent 74%, black 76%)' : '';
      applyAsset(frame, hasCustom, `/asset/avatar-frame-${player ? player.seat : 0}`, player && player.avatarFrameVersion);
      if (shell) {
        shell.classList.toggle('frame-hidden', mode !== 'default');
        shell.classList.toggle('frame-disabled', mode === 'hidden');
      }
    }

    function applyGapAvatar(image, frame, fallback, shell, player) {
      const hasAvatar = player && player.hasAvatar && !player.transparentAvatar;
      applyAsset(image, hasAvatar, `/asset/avatar-${player ? player.seat : 0}`, player && player.avatarVersion);
      fallback.textContent = player && player.nickname ? [...player.nickname][0] : '?';
      fallback.style.display = hasAvatar ? 'none' : 'grid';
      applyAvatarFrame(frame, shell, player);
    }

    function fitGapName(element, text) {
      element.textContent = text || '';
      let size = 25;
      element.style.fontSize = `${size}px`;
      while (element.scrollWidth > element.clientWidth && size > 13) {
        size -= 1;
        element.style.fontSize = `${size}px`;
      }
    }

    function fitOpponentValue(element, text) {
      element.textContent = text || '';
      let size = 19;
      element.style.fontSize = `${size}px`;
      while (element.scrollWidth > element.clientWidth && size > 16) {
        size -= 1;
        element.style.fontSize = `${size}px`;
      }
    }

    function fitOpponentName(element, text) {
      element.textContent = text || '';
      let size = 18;
      element.style.fontSize = `${size}px`;
      while (element.scrollWidth > element.clientWidth && size > 12) {
        size -= 1;
        element.style.fontSize = `${size}px`;
      }
    }

    function renderGapPanel(state) {
      const players = state.players || [];
      const bySeat = new Map(players.map(player => [Number(player.seat), player]));
      const reversal = state.selectedReversal || null;
      const seat = reversal ? Number(reversal.seat) : Number(state.gapSelectedSeat || 0);
      const player = bySeat.get(seat) || { seat, nickname: '', score: 0 };
      const nodes = gapNodes;
      fitGapName(nodes.name, player.nickname);
      nodes.score.textContent = Number(player.score || 0).toLocaleString('zh-CN');
      applyGapAvatar(nodes.avatar, nodes.avatarFrame, nodes.avatarFallback, nodes.avatarShell, player);

      nodes.waiting.style.display = reversal ? 'none' : 'grid';
      nodes.defenseList.style.display = 'none';
      nodes.target.style.display = reversal ? 'grid' : 'none';
      nodes.tsumo.style.display = reversal ? 'grid' : 'none';
      nodes.rank.style.display = reversal ? 'block' : 'none';
      nodes.points.style.display = reversal && state.showTotalPoints ? 'grid' : 'none';
      nodes.score.style.display = reversal ? 'block' : 'none';
      if (!reversal) return;

      nodes.rank.textContent = `当前第 ${Number(reversal.rank)} 位`;
      nodes.startValue.textContent = signed(reversal.startPoints);
      nodes.gameValue.textContent = signed(reversal.currentPoints);
      nodes.totalValue.textContent = `${signed(reversal.projectedTotalPoints)}pt`;
      nodes.target.textContent = `目标：${reversal.targetLabel || '逆转上一位'}`;
      fitOpponentValue(nodes.tsumoValue, reversal.targetSeat === null
        ? (reversal.targetLabel === '保持前二' ? '任意和牌保持前二' : '任意和牌保持一位')
        : (reversal.tsumo || '六倍役满仍不足'));
      nodes.defenseList.style.display = 'grid';
      const opponents = reversal.opponentThresholds || [];
      nodes.defenseRows.forEach((row, index) => {
        const opponentState = opponents[index];
        row.root.style.display = opponentState ? 'block' : 'none';
        if (!opponentState) return;
        const opponent = bySeat.get(Number(opponentState.opponentSeat));
        applyGapAvatar(row.avatar, row.avatarFrame, row.fallback, row.avatarShell, opponent);
        fitOpponentName(row.name, opponent && opponent.nickname);
        fitOpponentValue(row.ron.value, opponentState.ronToTarget);
        fitOpponentValue(row.drop.value, opponentState.dropWarning);
      });
    }

    function applyReversalPortrait(image, player, fallback) {
      const portrait = player?.sixiangPortrait;
      const show = portrait?.hasImage === true;
      const previousSrc = image.getAttribute('src');
      applyAsset(image, show, `/asset/sixiang-portrait-${player?.seat ?? 0}`, portrait?.version);
      if (!show || previousSrc !== image.getAttribute('src')) image.hidden = !show;
      if (fallback) fallback.hidden = !image.hidden;
    }

    function setReversalCondition(element, raw) {
      const text = String(raw ?? '').trim();
      const empty = !text || text === '-' || text === '—';
      element.textContent = empty ? '—' : text;
      const line = element.closest('.cond-line');
      (line || element).classList.toggle('empty', empty);
      element.style.fontSize = '';
      let size = Number.parseFloat(getComputedStyle(element).fontSize);
      const container = line || element;
      while (container.scrollWidth > container.clientWidth && size > 11) {
        element.style.fontSize = `${--size}px`;
      }
    }

    function renderSixiangReversal(state) {
      const bySeat = new Map((state.players || []).map(player => [Number(player.seat), player]));
      const reversal = state.selectedReversal;
      const player = bySeat.get(Number(reversal?.seat ?? state.gapSelectedSeat ?? 0));
      const nodes = sixiangReversalNodes;
      applyReversalPortrait(nodes.hero, player);
      nodes.waiting.hidden = !!reversal;
      nodes.body.hidden = !reversal;
      if (!reversal) return;

      nodes.name.textContent = player?.nickname || '—';
      nodes.target.textContent = reversal.targetLabel || '逆转上一位';
      setReversalCondition(nodes.tsumo, reversal.targetSeat === null
        ? (reversal.targetLabel === '保持前二' ? '任意和牌保持前二' : '任意和牌保持一位')
        : (reversal.tsumo || '六倍役满仍不足').toUpperCase());

      const opponents = reversal.opponentThresholds || [];
      nodes.rows.forEach((row, index) => {
        const threshold = opponents[index];
        row.band.hidden = !threshold;
        if (!threshold) return;
        const opponent = bySeat.get(Number(threshold.opponentSeat));
        const name = opponent?.nickname || `对手 ${index + 1}`;
        row.name.textContent = name;
        row.fallback.textContent = [...name][0];
        applyReversalPortrait(row.image, opponent, row.fallback);
        setReversalCondition(row.conditions[0].querySelector('.cond-num'), threshold.ronToTarget);
        setReversalCondition(row.conditions[1].querySelector('.cond-num'), threshold.dropWarning);
      });
    }
