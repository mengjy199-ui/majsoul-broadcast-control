    const stage = document.getElementById('stage');
    const leftBoard = document.getElementById('left-board');
    const logo = document.getElementById('logo');
    const bottomLeft = document.getElementById('bottom-left');
    const department = document.getElementById('department');
    const matchText = document.getElementById('match');
    const titles = document.getElementById('titles');
    const playersRoot = document.getElementById('players');
    const playerNodes = [];
    const previewMode = new URLSearchParams(location.search).get('preview') === '1';
    const scoreDeltaFormat = new Intl.NumberFormat('zh-CN', {
      signDisplay: 'exceptZero', maximumFractionDigits: 1, useGrouping: false
    });
    document.body.classList.toggle('preview', previewMode);

    function resize() {
      const scale = Math.min(innerWidth / 1920, innerHeight / 1080);
      stage.style.transform = `scale(${scale})`;
    }
    addEventListener('resize', resize);
    resize();

    function makePlayer(index) {
      const root = document.createElement('article');
      root.className = 'player';
      root.style.setProperty('--orbit-phase', `${-index * 10}s`);
      root.style.setProperty('--glow-phase', `${-index * 1.1}s`);
      root.style.setProperty('--sweep-phase', `${-index * 1.7}s`);
      const info = document.createElement('div'); info.className = 'info';
      const wind = document.createElement('div'); wind.className = 'wind';
      const name = document.createElement('div'); name.className = 'name';
      const team = document.createElement('div'); team.className = 'team';
      const score = document.createElement('div'); score.className = 'score';
      const pointSplit = document.createElement('div'); pointSplit.className = 'point-split';
      const startCell = document.createElement('div'); startCell.className = 'point-cell';
      const startLabel = document.createElement('small'); startLabel.textContent = 'START';
      const startValue = document.createElement('strong');
      startCell.append(startLabel, startValue);
      const gameCell = document.createElement('div'); gameCell.className = 'point-cell';
      const gameLabel = document.createElement('small'); gameLabel.textContent = 'GAME';
      const gameValue = document.createElement('strong');
      gameCell.append(gameLabel, gameValue);
      pointSplit.append(startCell, gameCell);
      const total = document.createElement('div'); total.className = 'total';
      const scoreValue = document.createElement('span'); scoreValue.className = 'number-current';
      const totalValue = document.createElement('span'); totalValue.className = 'number-current';
      score.append(scoreValue);
      total.append(totalValue);
      const avatarShell = document.createElement('div'); avatarShell.className = 'avatar-shell';
      const avatar = document.createElement('img'); avatar.className = 'avatar'; avatar.alt = '';
      const avatarFrame = document.createElement('img'); avatarFrame.className = 'avatar-frame'; avatarFrame.alt = '';
      const orbit = document.createElementNS('http://www.w3.org/2000/svg', 'svg');
      orbit.classList.add('avatar-orbit');
      orbit.setAttribute('viewBox', '0 0 144 144');
      orbit.setAttribute('aria-hidden', 'true');
      orbit.setAttribute('focusable', 'false');
      const orbitTrack = document.createElementNS('http://www.w3.org/2000/svg', 'g');
      orbitTrack.classList.add('orbit-track');
      for (const [className, radius] of [['orbit-base', '69'], ['orbit-arc', '69']]) {
        const circle = document.createElementNS('http://www.w3.org/2000/svg', 'circle');
        circle.classList.add(className);
        circle.setAttribute('cx', '72'); circle.setAttribute('cy', '72'); circle.setAttribute('r', radius);
        orbitTrack.append(circle);
      }
      const orbitHead = document.createElementNS('http://www.w3.org/2000/svg', 'circle');
      orbitHead.classList.add('orbit-head');
      orbitHead.setAttribute('cx', '141'); orbitHead.setAttribute('cy', '72'); orbitHead.setAttribute('r', '2.5');
      orbitTrack.append(orbitHead);
      orbit.append(orbitTrack);
      const divider = document.createElement('div'); divider.className = 'divider-effects';
      divider.setAttribute('aria-hidden', 'true');
      const starGlow = document.createElement('span'); starGlow.className = 'star-glow';
      const sweep = document.createElement('span'); sweep.className = 'line-sweep';
      divider.append(starGlow, sweep);
      avatarShell.append(avatar, avatarFrame, orbit);
      info.append(score, pointSplit, total);
      root.append(info, avatarShell, name, team, wind);
      root.append(divider);
      playersRoot.append(root);
      return { root, wind, name, team, score, pointSplit, startValue, gameValue, total, scoreValue, totalValue, avatarShell, avatar, avatarFrame, avatarVersion: null, lastScore: null, lastTotal: null };
    }
    for (let i = 0; i < 4; i++) playerNodes.push(makePlayer(i));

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
