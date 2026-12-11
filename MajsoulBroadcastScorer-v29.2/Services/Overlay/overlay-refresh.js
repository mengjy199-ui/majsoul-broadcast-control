    async function refresh() {
      const controller = new AbortController();
      const timeout = setTimeout(() => controller.abort(), 2000);
      try {
        const stateEndpoint = previewMode ? '/api/preview-state' : '/api/state';
        const response = await fetch(stateEndpoint, { cache: 'no-store', signal: controller.signal });
        if (!response.ok) return;
        const state = await response.json();
        if (!state || !Array.isArray(state.players) || state.players.some(player => !player || typeof player !== 'object')) return;
        const revision = Number(state.revision || 0);
        if (revision === lastRevision) return;
        isRehearsal = state.isRehearsal === true;
        const sixiang = state.layoutStyle === 'sixiangCards';
        const gapConditions = state.layoutStyle === 'gapConditions';
        const sixiangReversal = state.layoutStyle === 'sixiangReversal';
        stage.classList.toggle('sixiang', sixiang);
        stage.classList.toggle('gap-conditions', gapConditions);
        stage.classList.toggle('sixiang-reversal', sixiangReversal);
        if (sixiang) {
          renderSixiang(state);
          lastRevision = revision;
          return;
        }
        if (sixiangReversal) {
          renderSixiangReversal(state);
          lastRevision = revision;
          return;
        }
        const teamMode = state.layoutStyle === 'teamMode';
        const sanmaMode = state.layoutStyle === 'frierenSanma';
        const frierenMode = state.layoutStyle === 'frierenVerticalAvatar' || sanmaMode;
        const matchMode = state.layoutStyle === 'verticalMatch';
        const showCurrentScore = matchMode && state.verticalNumberMode === 'score';
        const verticalAvatar = state.layoutStyle === 'verticalAvatar' || frierenMode || teamMode || matchMode;
        stage.classList.toggle('vertical-avatar', verticalAvatar);
        stage.classList.toggle('brand-avatar', state.layoutStyle === 'verticalAvatar' || frierenMode || matchMode);
        stage.classList.toggle('frieren-avatar', frierenMode);
        stage.classList.toggle('frieren-sanma', sanmaMode);
        if (sanmaMode)
          stage.style.setProperty('--sanma-gap', `${Math.max(0, Math.min(64, Number(state.sanmaPlayerGap ?? 16)))}px`);
        const universal = state.cardNames != null && (frierenMode || matchMode);
        stage.classList.toggle('universal', universal);
        stage.classList.toggle('with-team', universal && state.cardNames === 2);
        const seats = state.players.length || 4;
        const height = state.cardNames === 2 ? 186 : 150;
        const gap = Number(state.sanmaPlayerGap || 0);
        stage.style.setProperty('--cards', seats);
        stage.style.setProperty('--card-height', height + 'px');
        stage.style.setProperty('--card-gap', gap + 'px');
        stage.style.setProperty('--cards-top', Math.min(seats === 3 ? 250 : 300, 1060 - seats * height - (seats - 1) * gap) + 'px');
        stage.style.setProperty('--team-font', state.teamFont + 'px');
        stage.style.setProperty('--avatar-size', state.avatarScale + '%');
        stage.style.setProperty('--avatar-left', ((100 - state.avatarScale) / 2 + state.avatarOffsetX) + '%');
        stage.style.setProperty('--avatar-top', ((100 - state.avatarScale) / 2 + state.avatarOffsetY) + '%');
        stage.classList.toggle('team-mode', teamMode);
        applyAsset(leftBoard, state.hasLeftBoard, '/asset/left-board', state.leftBoardVersion);
        leftBoard.style.objectPosition = `${Number(state.leftBoardFocusX ?? 50)}% ${Number(state.leftBoardFocusY ?? 50)}%`;
        applyAsset(logo, state.logo && state.logo.hasImage, '/asset/logo', state.logo && state.logo.version);
        applyAsset(bottomLeft, state.bottomLeft && state.bottomLeft.hasImage, '/asset/bottom-left', state.bottomLeft && state.bottomLeft.version);
        placeFromState(logo, state.logo || {});
        placeFromState(bottomLeft, state.bottomLeft || {});
        const logoBottom = Number.parseFloat(logo.style.top || '0') + Number.parseFloat(logo.style.height || '0');
        titles.style.top = `${Math.min(760, logoBottom + 18)}px`;
        department.textContent = state.department || '';
        matchText.textContent = state.matchText || '';
        if (gapConditions) {
          renderGapPanel(state);
          lastRevision = revision;
          return;
        }

        for (let i = 0; i < playerNodes.length; i++) {
          const player = (state.players || [])[i];
          const nodes = playerNodes[i];
          nodes.root.hidden = !player;
          if (!player) continue;
          nodes.root.classList.toggle('riichi', player.riichi === true);
          nodes.wind.textContent = player.wind || '?';
          nodes.wind.classList.toggle('east', player.wind === '东');
          if (universal ? state.cardNames === 1 : matchMode && state.verticalNameMode === 'teamName')
            fitName(nodes.name, player.teamName || '暂无队伍');
          else
            fitName(nodes.name, player.nickname);
          fitTeam(nodes.team, player.teamName);
          if (frierenMode) {
            const numberMode = sanmaMode ? state.sanmaNumberMode : state.frierenFourNumberMode;
            const points = numberMode === 'thisGame' ? player.sanmaThisGame
              : sanmaMode ? player.sanmaCumulative : player.frierenFourCumulative;
            const showingPoints = numberMode === 'thisGame' || numberMode === 'cumulative';
            const value = points == null ? '—' : scoreDeltaFormat.format(points);
            nodes.total.style.display = 'block';
            nodes.totalValue.textContent = showingPoints ? value : String(player.score);
            nodes.lastTotal = null;
            fitTotal(nodes.total, nodes.totalValue);
            applyAsset(nodes.avatar, player.hasAvatar && !player.transparentAvatar, `/asset/avatar-${i}`, player.avatarVersion);
            applyAvatarFrame(nodes.avatarFrame, nodes.avatarShell, player);
            continue;
          }
          nodes.lastScore = transitionNumber(
            nodes.score,
            nodes.scoreValue,
            nodes.lastScore,
            player.score,
            (element, value) => fitScore(nodes.score, element, value),
            () => fitScore(nodes.score, nodes.scoreValue, player.score));
          const numberKind = showCurrentScore ? 'score' : 'totalPoints';
          if (nodes.lastTotalKind !== numberKind) {
            nodes.lastTotal = null;
            nodes.lastTotalKind = numberKind;
          }
          nodes.lastTotal = transitionNumber(
            nodes.total,
            nodes.totalValue,
            nodes.lastTotal,
            showCurrentScore ? player.score : player.totalPoints,
            showCurrentScore ? (element, value) => { element.textContent = String(Math.trunc(Number(value || 0))); } : renderTotal,
            () => fitTotal(nodes.total, nodes.totalValue));
          nodes.startValue.textContent = signed(player.startPoints);
          nodes.gameValue.textContent = signed(player.gamePoints);
          nodes.pointSplit.style.display = verticalAvatar && state.showTotalPoints ? 'grid' : 'none';
          nodes.total.style.display = showCurrentScore || state.showTotalPoints ? 'block' : 'none';
          const showAvatar = player.hasAvatar && !player.transparentAvatar;
          applyAsset(nodes.avatar, showAvatar, `/asset/avatar-${i}`, player.avatarVersion);
          applyAvatarFrame(nodes.avatarFrame, nodes.avatarShell, player);
        }
        lastRevision = revision;
      } catch {
        // 保留最后一次成功画面，网络抖动时不闪空。
      } finally {
        clearTimeout(timeout);
        setTimeout(refresh, 250);
      }
    }
    refresh();
