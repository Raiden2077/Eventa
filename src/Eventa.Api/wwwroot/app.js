const STORAGE_KEYS = {
  studentId: 'eventa_student_id',
  ownerToken: 'eventa_owner_token',
  profile: 'eventa_student_profile'
};

const state = {
  categories: ['ВСЕ', 'ХАКАТОНЫ', 'ТУСЫ И КЛУБЫ', 'СПОРТ', 'ЛЕКЦИИ И НАУКА'],
  events: [],
  teamRequests: [],
  summary: null,
  selectedCategory: 'ВСЕ',
  onlyUrgentTeam: false,
  searchText: '',
  wallStatusFilter: 'active',
  wallSearchText: '',
  activeModalEventId: null,
  highlightedEventId: null
};

function getOrCreateToken(key) {
  let token = localStorage.getItem(key);
  if (!token) {
    token = (typeof crypto !== 'undefined' && crypto.randomUUID)
      ? crypto.randomUUID()
      : 'id-' + Math.random().toString(36).slice(2) + Date.now().toString(36);
    localStorage.setItem(key, token);
  }
  return token;
}

function getStudentProfile() {
  try {
    const raw = localStorage.getItem(STORAGE_KEYS.profile);
    if (raw) return JSON.parse(raw);
  } catch (_) {}

  // Telegram Mini App auto-detection (Roadmap Stage 2 readiness)
  const tgUser = window.Telegram && window.Telegram.WebApp && window.Telegram.WebApp.initDataUnsafe
    ? window.Telegram.WebApp.initDataUnsafe.user
    : null;
  if (tgUser && tgUser.username) {
    return {
      name: tgUser.first_name || '',
      telegram: '@' + tgUser.username
    };
  }
  return { name: '', telegram: '' };
}

function saveStudentProfile(profile) {
  localStorage.setItem(STORAGE_KEYS.profile, JSON.stringify(profile));
  updateProfilePill();
}

function updateProfilePill() {
  const pill = document.getElementById('profilePillBtn');
  if (!pill) return;
  const profile = getStudentProfile();
  if (profile.telegram) {
    pill.textContent = '⚡ ' + profile.telegram;
  } else if (profile.name) {
    pill.textContent = '⚡ ' + profile.name.split(',')[0];
  } else {
    pill.textContent = '⚡ ПРОФИЛЬ';
  }
}

function authHeaders(extra = {}) {
  const profile = getStudentProfile();
  const headers = {
    'Content-Type': 'application/json',
    'X-Student-Id': getOrCreateToken(STORAGE_KEYS.studentId),
    'X-Owner-Token': getOrCreateToken(STORAGE_KEYS.ownerToken),
    ...extra
  };
  if (profile.name) headers['X-Student-Label'] = encodeHeaderUtf8(profile.name);
  if (profile.telegram) headers['X-Student-Tg'] = profile.telegram;
  return headers;
}

// ASCII-safe header helper so Cyrillic profile names never fail fetch header checks
function encodeHeaderUtf8(str) {
  return str.replace(/[^\x20-\x7E]/g, '?');
}

function escapeHtml(value) {
  if (value === null || value === undefined) return '';
  return String(value)
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&#39;');
}

async function apiRequest(url, options = {}) {
  const response = await fetch(url, {
    ...options,
    headers: {
      ...authHeaders(),
      ...(options.headers || {})
    }
  });

  if (response.status === 204) return null;

  const text = await response.text();
  const data = text ? JSON.parse(text) : null;
  if (!response.ok) {
    throw new Error((data && data.error) || 'Что-то пошло не так на сервере');
  }
  return data;
}

async function loadBootstrap() {
  try {
    const data = await apiRequest('/api/bootstrap', { method: 'GET' });
    state.categories = data.categories || state.categories;
    state.events = data.events || [];
    state.teamRequests = data.teamRequests || [];
    state.summary = data.summary || null;

    renderSummary();
    renderFilterStickers();
    renderEventCards();
    renderTeammatesWall();
    handleHashDeepLink();
  } catch (err) {
    showZineToast(err.message || 'Не удалось загрузить афишу');
  }
}

function renderSummary() {
  if (!state.summary) return;
  document.getElementById('statEventsCount').textContent = state.summary.totalEvents;
  document.getElementById('statTeammatesCount').textContent = state.summary.activeTeamRequestsCount;
  document.getElementById('statGoingTotal').textContent = state.summary.totalGoingCount;
  document.getElementById('statFormedTeams').textContent = state.summary.formedTeamsCount;
}

function renderFilterStickers() {
  const wrap = document.getElementById('filterStickers');
  wrap.innerHTML = state.categories.map((cat, idx) => {
    const active = cat === state.selectedCategory;
    const rot = idx % 2 === 0 ? 'rotate(-1deg)' : 'rotate(1deg)';
    const count = cat === 'ВСЕ'
      ? state.events.length
      : state.events.filter(e => e.category === cat).length;

    return `
      <button
        type="button"
        onclick="selectCategoryByIndex(${idx})"
        style="transform: ${active ? 'scale(1.04)' : rot};"
        class="brutal-btn ${active ? 'btn-electric' : 'btn-paper'} btn-md"
      >
        ${escapeHtml(cat)} (${count})
      </button>
    `;
  }).join('');
}

function selectCategoryByIndex(idx) {
  const cat = state.categories[idx];
  if (!cat) return;
  state.selectedCategory = cat;
  renderFilterStickers();
  renderEventCards();
}

function resetAllFilters() {
  state.selectedCategory = 'ВСЕ';
  state.onlyUrgentTeam = false;
  state.searchText = '';
  document.getElementById('urgentTeamToggle').checked = false;
  document.getElementById('heroSearchInput').value = '';
  renderFilterStickers();
  renderEventCards();
}

function getEventBannerVisual(variant) {
  if (variant === 0) {
    return {
      banner: 'theme-electric',
      badge: 'background: var(--paper); color: var(--ink);'
    };
  }
  if (variant === 1) {
    return {
      banner: 'theme-ink',
      badge: 'background: var(--electric); color: var(--paper); border-color: var(--paper);'
    };
  }
  return {
    banner: 'theme-paper zine-hatch',
    badge: 'background: var(--ink); color: var(--paper);'
  };
}

function renderEventCards() {
  const grid = document.getElementById('eventsPosterGrid');
  const emptyBox = document.getElementById('emptyStateBox');
  const q = state.searchText.trim().toLowerCase();

  const filtered = state.events.filter(ev => {
    const matchCat = state.selectedCategory === 'ВСЕ' || ev.category === state.selectedCategory;
    const matchUrgent = !state.onlyUrgentTeam || ev.hasTeamCall;
    if (!matchCat || !matchUrgent) return false;
    if (!q) return true;

    const reqMatch = state.teamRequests.some(r =>
      r.eventId === ev.id &&
      r.status === 'active' &&
      (r.roleTag.toLowerCase().includes(q) || r.bio.toLowerCase().includes(q))
    );

    return ev.title.toLowerCase().includes(q) ||
      ev.location.toLowerCase().includes(q) ||
      ev.category.toLowerCase().includes(q) ||
      (ev.description && ev.description.toLowerCase().includes(q)) ||
      (ev.organizer && ev.organizer.toLowerCase().includes(q)) ||
      reqMatch;
  });

  if (filtered.length === 0) {
    grid.innerHTML = '';
    emptyBox.classList.remove('hidden');
    return;
  }

  emptyBox.classList.add('hidden');
  grid.innerHTML = filtered.map(ev => {
    const visual = getEventBannerVisual(ev.themeVariant);
    const highlightClass = state.highlightedEventId === ev.id ? 'is-highlighted' : '';

    return `
      <article id="event-${ev.id}" style="transform: rotate(${escapeHtml(ev.tilt)});" class="poster-card ${highlightClass}">
        <div>
          <div class="card-banner ${visual.banner}">
            <div class="badge-row">
              <span class="cat-badge" style="${visual.badge}">
                ${escapeHtml(ev.category)}
              </span>

              ${ev.hasTeamCall ? `
                <span class="urgent-badge">🔥 НУЖНЫ ЛЮДИ В ТИМУ</span>
              ` : ''}
            </div>

            <h3 class="card-title">${escapeHtml(ev.title)}</h3>
          </div>

          <div class="card-body">
            ${ev.description ? `<p class="card-desc">${escapeHtml(ev.description)}</p>` : ''}

            <div class="meta-line">
              <span class="meta-label-dark">КОГДА</span>
              <span>${escapeHtml(ev.dateLabel)}</span>
            </div>

            <div class="meta-line">
              <span class="meta-label-light">ГДЕ</span>
              <span style="overflow: hidden; text-overflow: ellipsis; white-space: nowrap;">${escapeHtml(ev.location)}</span>
            </div>

            <div class="going-row">
              <div class="going-pill">
                УЖЕ ИДУТ: <span style="color: var(--electric); font-size: 14px;">${ev.goingCount}</span>
              </div>

              ${ev.isGoing ? `<div class="stamp-badge">ТЫ В СПИСКЕ ✓</div>` : ''}
            </div>

            <div class="card-owner-bar">
              <span>${ev.organizer ? 'ОРГ: ' + escapeHtml(ev.organizer) : 'КАМПУС'}</span>
              <div style="display: flex; gap: 6px;">
                <button type="button" onclick="shareEventById(${ev.id})" class="mini-link-btn" title="Скопировать ссылку на событие">
                  🔗 ШЕРИНГ
                </button>
                ${ev.isMine ? `
                  <button type="button" onclick="deleteMyEvent(${ev.id})" class="mini-link-btn" title="Удалить свой ивент">
                    ✕ УДАЛИТЬ
                  </button>
                ` : ''}
              </div>
            </div>
          </div>
        </div>

        <div class="ticket-perforation">
          <button
            type="button"
            onclick="toggleGoing(${ev.id})"
            class="brutal-btn ${ev.isGoing ? 'btn-ink' : 'btn-electric'} btn-md"
          >
            ${ev.isGoing ? 'В СПИСКЕ ✓' : 'Я В ДЕЛЕ!'}
          </button>

          <button
            type="button"
            onclick="openTeamModal(${ev.id}, false)"
            class="brutal-btn btn-paper btn-paper-lime btn-md"
          >
            ТИМА (${ev.activeTeamCount})
          </button>
        </div>
      </article>
    `;
  }).join('');
}

async function toggleGoing(eventId) {
  try {
    const profile = getStudentProfile();
    const res = await apiRequest(`/api/events/${eventId}/going`, {
      method: 'POST',
      body: JSON.stringify({
        studentLabel: profile.name || null,
        telegram: profile.telegram || null
      })
    });

    const ev = state.events.find(item => item.id === eventId);
    if (ev) {
      ev.isGoing = res.isGoing;
      ev.goingCount = res.goingCount;
      if (res.isGoing) {
        showZineToast(`ШТАМП ПОСТАВЛЕН! ТЫ В СПИСКЕ НА «${ev.title}»`);
      } else {
        showZineToast(`ОТМЕТКА СНЯТА С «${ev.title}»`);
      }
    }

    if (res.summary) {
      state.summary = res.summary;
      renderSummary();
    }
    renderEventCards();
  } catch (err) {
    showZineToast(err.message);
  }
}

async function deleteMyEvent(eventId) {
  try {
    await apiRequest(`/api/events/${eventId}`, { method: 'DELETE' });
    state.events = state.events.filter(e => e.id !== eventId);
    state.teamRequests = state.teamRequests.filter(r => r.eventId !== eventId);
    await refreshSummary();
    renderFilterStickers();
    renderEventCards();
    renderTeammatesWall();
    showZineToast('ИВЕНТ УДАЛЕН С ДОСКИ');
  } catch (err) {
    showZineToast(err.message);
  }
}

function getStickerVisual(variant, status) {
  if (status === 'found') {
    return {
      card: 'theme-paper zine-hatch',
      roleBadge: 'background: var(--lime); color: var(--ink);',
      isDarkText: true
    };
  }
  if (variant === 0) {
    return {
      card: 'theme-paper',
      roleBadge: 'background: var(--electric); color: var(--paper);',
      isDarkText: true
    };
  }
  if (variant === 1) {
    return {
      card: 'theme-electric',
      roleBadge: 'background: var(--lime); color: var(--ink);',
      isDarkText: false
    };
  }
  return {
    card: 'theme-lime',
    roleBadge: 'background: var(--ink); color: var(--paper);',
    isDarkText: true
  };
}

function setWallStatusFilter(status) {
  state.wallStatusFilter = status;
  const activeBtn = document.getElementById('wallTabActive');
  const foundBtn = document.getElementById('wallTabFound');
  const allBtn = document.getElementById('wallTabAll');

  [activeBtn, foundBtn, allBtn].forEach(btn => {
    btn.classList.remove('btn-lime');
    btn.classList.add('btn-paper');
  });

  const currentBtn = status === 'active' ? activeBtn : status === 'found' ? foundBtn : allBtn;
  currentBtn.classList.remove('btn-paper');
  currentBtn.classList.add('btn-lime');

  renderTeammatesWall();
}

function renderTeammatesWall() {
  const wall = document.getElementById('teammatesWallGrid');
  const emptyBox = document.getElementById('wallEmptyBox');
  const q = state.wallSearchText.trim().toLowerCase();

  const activeCount = state.teamRequests.filter(r => r.status === 'active').length;
  const foundCount = state.teamRequests.filter(r => r.status === 'found').length;
  document.getElementById('wallTabActive').textContent = `ИЩУТ ТИМУ (${activeCount})`;
  document.getElementById('wallTabFound').textContent = `ТИМА СОБРАНА ✓ (${foundCount})`;
  document.getElementById('wallTabAll').textContent = `ВСЕ СТИКЕРЫ (${state.teamRequests.length})`;

  const items = state.teamRequests.filter(req => {
    const matchStatus = state.wallStatusFilter === 'all' || req.status === state.wallStatusFilter;
    if (!matchStatus) return false;
    if (!q) return true;
    return req.author.toLowerCase().includes(q) ||
      req.roleTag.toLowerCase().includes(q) ||
      req.bio.toLowerCase().includes(q) ||
      req.telegram.toLowerCase().includes(q) ||
      req.eventTitle.toLowerCase().includes(q);
  });

  if (items.length === 0) {
    wall.innerHTML = '';
    emptyBox.classList.remove('hidden');
    return;
  }

  emptyBox.classList.add('hidden');
  wall.innerHTML = items.map(req => {
    const vis = getStickerVisual(req.themeVariant, req.status);
    const tgClean = req.telegram.replace(/^@/, '');

    return `
      <div style="transform: rotate(${escapeHtml(req.tilt)});" class="wall-sticker ${vis.card}">
        <div style="display: flex; flex-direction: column; gap: 12px;">
          <div class="wall-sticker-top">
            <span class="role-pill" style="${vis.roleBadge}">
              ${escapeHtml(req.roleTag)}
            </span>
            <span class="author-pill">
              ${escapeHtml(req.author)}
            </span>
          </div>

          ${req.status === 'found' ? `
            <div>
              <span class="stamp-badge" style="display: inline-block;">ТИМА СОБРАНА ✓</span>
            </div>
          ` : ''}

          <button type="button" onclick="openTeamModal(${req.eventId}, false)" class="wall-event-link">
            → ${escapeHtml(req.eventTitle)}
          </button>

          <p class="wall-bio">«${escapeHtml(req.bio)}»</p>

          ${req.isMine ? `
            <div style="display: flex; flex-wrap: wrap; gap: 6px;">
              <button type="button" onclick="toggleTeamRequestStatus(${req.id}, '${req.status === 'active' ? 'found' : 'active'}')" class="mini-link-btn" style="background: var(--paper); color: var(--ink);">
                ${req.status === 'active' ? '✓ ТИМА НАЙДЕНА' : '↺ ВЕРНУТЬ В ПОИСК'}
              </button>
              <button type="button" onclick="deleteTeamRequest(${req.id})" class="mini-link-btn" style="background: var(--paper); color: var(--ink);">
                ✕ СНЯТЬ
              </button>
            </div>
          ` : ''}
        </div>

        <div class="wall-footer ${vis.isDarkText ? 'wall-footer-dark-border' : 'wall-footer-light-border'}">
          <span class="tg-pill">${escapeHtml(req.telegram)}</span>

          <div style="display: flex; gap: 6px;">
            <button type="button" onclick="copyTgByRequestId(${req.id})" class="brutal-btn btn-lime btn-sm">
              СКОПИРОВАТЬ TG
            </button>
            <a href="https://t.me/${encodeURIComponent(tgClean)}" target="_blank" rel="noopener" onclick="trackTgClick()" class="brutal-btn btn-paper btn-sm">
              TG ↗
            </a>
          </div>
        </div>
      </div>
    `;
  }).join('');
}

async function trackTgClick() {
  try {
    const summary = await apiRequest('/api/analytics/tg-click', { method: 'POST', body: '{}' });
    state.summary = summary;
  } catch (_) {}
}

function copyTgByRequestId(requestId) {
  const req = state.teamRequests.find(r => r.id === requestId);
  if (!req) return;
  return copyTgContact(req.telegram, req.author);
}

function shareEventById(eventId) {
  const ev = state.events.find(e => e.id === eventId);
  return shareEventLink(eventId, ev ? ev.title : 'ДВИЖ КАМПУСА');
}

async function copyTgContact(tg, author) {
  try {
    if (navigator.clipboard && navigator.clipboard.writeText) {
      await navigator.clipboard.writeText(tg);
    } else {
      fallbackCopyText(tg);
    }
  } catch (_) {
    fallbackCopyText(tg);
  }

  trackTgClick();
  const shortAuthor = (author || '').split(',')[0].trim();
  showZineToast(`КОНТАКТ ${tg} (${shortAuthor}) СКОПИРОВАН!`);
}

async function shareEventLink(eventId, title) {
  const url = `${window.location.origin}/#event-${eventId}`;
  try {
    if (navigator.clipboard && navigator.clipboard.writeText) {
      await navigator.clipboard.writeText(url);
    } else {
      fallbackCopyText(url);
    }
  } catch (_) {
    fallbackCopyText(url);
  }
  showZineToast(`ССЫЛКА НА «${title}» В БУФЕРЕ — КИДАЙ В ЧАТ ГРУППЫ!`);
}

function fallbackCopyText(text) {
  const el = document.createElement('textarea');
  el.value = text;
  el.setAttribute('readonly', '');
  el.style.position = 'fixed';
  el.style.left = '-9999px';
  el.style.opacity = '0';
  document.body.appendChild(el);
  el.focus();
  el.select();
  el.setSelectionRange(0, 99999);
  try { document.execCommand('copy'); } catch (_) {}
  document.body.removeChild(el);
}

// ==================== МОДАЛКА ПОИСКА ТИМЫ ====================
function openTeamModal(eventId = null, focusForm = false) {
  state.activeModalEventId = eventId;
  const modal = document.getElementById('teamModal');
  const titleEl = document.getElementById('teamModalTitle');
  const tagEl = document.getElementById('teamModalTag');
  const selectEl = document.getElementById('formTeamEvent');

  selectEl.innerHTML = state.events.map(ev => `
    <option value="${ev.id}" ${ev.id === eventId ? 'selected' : ''}>${escapeHtml(ev.title)}</option>
  `).join('');

  if (eventId) {
    const ev = state.events.find(e => e.id === eventId);
    tagEl.textContent = 'ТИМА НА ЭТОТ ДВИЖ';
    titleEl.textContent = ev ? ev.title : 'МЕРОПРИЯТИЕ КАМПУСА';
  } else {
    tagEl.textContent = 'ОБЩАЯ СТЕНА КАМПУСА';
    titleEl.textContent = 'ВСЕ СТУДЕНТЫ В ПОИСКЕ ТИМЫ';
  }

  prefillTeamFormFromProfile();
  renderModalTeamList();

  modal.classList.remove('hidden');

  if (focusForm) {
    setTimeout(() => {
      const authorEl = document.getElementById('formTeamAuthor');
      if (authorEl && !authorEl.value) {
        authorEl.focus();
      } else {
        document.getElementById('formTeamRole').focus();
      }
    }, 80);
  }
}

function prefillTeamFormFromProfile() {
  const profile = getStudentProfile();
  const authorInput = document.getElementById('formTeamAuthor');
  const tgInput = document.getElementById('formTeamTg');
  if (profile.name && !authorInput.value) authorInput.value = profile.name;
  if (profile.telegram && !tgInput.value) tgInput.value = profile.telegram;
}

function closeTeamModal() {
  document.getElementById('teamModal').classList.add('hidden');
}

function renderModalTeamList() {
  const listEl = document.getElementById('teamModalList');
  const counterEl = document.getElementById('teamModalCounter');

  const items = state.activeModalEventId
    ? state.teamRequests.filter(r => r.eventId === state.activeModalEventId && r.status === 'active')
    : state.teamRequests.filter(r => r.status === 'active');

  counterEl.textContent = `${items.length} АНКЕТ`;

  if (items.length === 0) {
    listEl.innerHTML = `
      <div style="background: var(--paper); border: 3px dashed var(--ink); border-radius: 16px; padding: 20px; text-align: center; font-weight: 700; font-size: 14px;">
        На этот движ пока никто не повесил стикер. Будь первым — заполни форму ниже!
      </div>
    `;
    return;
  }

  listEl.innerHTML = items.map(req => {
    const tgClean = req.telegram.replace(/^@/, '');
    return `
      <div class="modal-request-item shadow-brutal-sm">
        <div style="display: flex; flex-direction: column; gap: 6px;">
          <div style="display: flex; flex-wrap: wrap; align-items: center; gap: 8px;">
            <span class="cat-badge" style="background: var(--ink); color: var(--paper);">
              ${escapeHtml(req.roleTag)}
            </span>
            <span style="font-weight: 900; font-size: 12px; color: var(--electric);">${escapeHtml(req.author)}</span>
            ${!state.activeModalEventId ? `<span style="font-size: 11px; font-weight: 700;">• ${escapeHtml(req.eventTitle)}</span>` : ''}
          </div>
          <p style="margin: 0; font-weight: 700; font-size: 13px;">${escapeHtml(req.bio)}</p>
        </div>

        <div style="display: flex; gap: 6px; flex-shrink: 0;">
          <button type="button" onclick="copyTgByRequestId(${req.id})" class="brutal-btn btn-lime btn-sm">
            ${escapeHtml(req.telegram)} 📋
          </button>
          <a href="https://t.me/${encodeURIComponent(tgClean)}" target="_blank" rel="noopener" onclick="trackTgClick()" class="brutal-btn btn-paper btn-sm">
            ↗
          </a>
        </div>
      </div>
    `;
  }).join('');
}

document.getElementById('teamRequestForm').addEventListener('submit', async function (e) {
  e.preventDefault();

  const eventId = parseInt(document.getElementById('formTeamEvent').value, 10);
  const author = document.getElementById('formTeamAuthor').value.trim();
  const roleTag = document.getElementById('formTeamRole').value.trim();
  const telegram = document.getElementById('formTeamTg').value.trim();
  const bio = document.getElementById('formTeamBio').value.trim();

  try {
    const created = await apiRequest('/api/team-requests', {
      method: 'POST',
      body: JSON.stringify({ eventId, author, roleTag, bio, telegram })
    });

    // Save profile quietly for zero-friction reuse
    saveStudentProfile({ name: author, telegram: created.telegram });

    state.teamRequests.unshift(created);
    const ev = state.events.find(item => item.id === eventId);
    if (ev) {
      ev.activeTeamCount += 1;
      ev.hasTeamCall = true;
    }

    await refreshSummary();
    this.reset();
    document.getElementById('formTeamEvent').value = eventId;
    prefillTeamFormFromProfile();

    renderEventCards();
    renderTeammatesWall();
    renderModalTeamList();
    showZineToast('СТИКЕР ПОВЕШЕН НА СТЕНУ! ЖДИ СООБЩЕНИЙ В TG');
  } catch (err) {
    showZineToast(err.message);
  }
});

async function toggleTeamRequestStatus(requestId, nextStatus) {
  try {
    const updated = await apiRequest(`/api/team-requests/${requestId}/status`, {
      method: 'PATCH',
      body: JSON.stringify({ status: nextStatus })
    });

    const idx = state.teamRequests.findIndex(r => r.id === requestId);
    if (idx !== -1) state.teamRequests[idx] = updated;

    // Reload events to keep activeTeamCount & hasTeamCall exact
    const freshEvents = await apiRequest('/api/events', { method: 'GET' });
    state.events = freshEvents;
    await refreshSummary();

    renderEventCards();
    renderTeammatesWall();
    showZineToast(nextStatus === 'found' ? 'КАЙФ! ТИМА СОБРАНА ✓' : 'СТИКЕР СНОВА В ПОИСКЕ');
  } catch (err) {
    showZineToast(err.message);
  }
}

async function deleteTeamRequest(requestId) {
  try {
    await apiRequest(`/api/team-requests/${requestId}`, { method: 'DELETE' });
    state.teamRequests = state.teamRequests.filter(r => r.id !== requestId);
    state.events = await apiRequest('/api/events', { method: 'GET' });
    await refreshSummary();
    renderEventCards();
    renderTeammatesWall();
    showZineToast('СТИКЕР СНЯТ СО СТЕНЫ');
  } catch (err) {
    showZineToast(err.message);
  }
}

// ==================== МОДАЛКА: ЗАКИНУТЬ СВОЙ ИВЕНТ ====================
function openCreateEventModal() {
  document.getElementById('createEventModal').classList.remove('hidden');
  setTimeout(() => document.getElementById('newEventTitle').focus(), 80);
}

function closeCreateEventModal() {
  document.getElementById('createEventModal').classList.add('hidden');
}

document.getElementById('createEventForm').addEventListener('submit', async function (e) {
  e.preventDefault();

  const payload = {
    title: document.getElementById('newEventTitle').value.trim(),
    category: document.getElementById('newEventCategory').value,
    dateLabel: document.getElementById('newEventDate').value.trim(),
    location: document.getElementById('newEventLocation').value.trim(),
    organizer: document.getElementById('newEventOrganizer').value.trim(),
    description: document.getElementById('newEventDescription').value.trim(),
    urgentTeam: document.getElementById('newEventNeedTeam').checked
  };

  try {
    const created = await apiRequest('/api/events', {
      method: 'POST',
      body: JSON.stringify(payload)
    });

    state.events.unshift(created);
    await refreshSummary();

    this.reset();
    document.getElementById('newEventNeedTeam').checked = true;
    closeCreateEventModal();
    renderFilterStickers();
    renderEventCards();
    scrollToAfisha();
    showZineToast('НОВЫЙ ДВИЖ ОПУБЛИКОВАН В АФИШЕ!');
  } catch (err) {
    showZineToast(err.message);
  }
});

// ==================== МОДАЛКА: БЫСТРЫЙ ПРОФИЛЬ ====================
function openProfileModal() {
  const profile = getStudentProfile();
  document.getElementById('profileNameInput').value = profile.name || '';
  document.getElementById('profileTgInput').value = profile.telegram || '';
  document.getElementById('profileModal').classList.remove('hidden');
}

function closeProfileModal() {
  document.getElementById('profileModal').classList.add('hidden');
}

document.getElementById('profileForm').addEventListener('submit', function (e) {
  e.preventDefault();
  const name = document.getElementById('profileNameInput').value.trim();
  let telegram = document.getElementById('profileTgInput').value.trim();
  if (telegram && !telegram.startsWith('@')) {
    telegram = '@' + telegram.replace(/^https?:\/\/t\.me\//i, '').replace(/^t\.me\//i, '');
  }

  saveStudentProfile({ name, telegram });
  closeProfileModal();
  showZineToast('ПРОФИЛЬ СОХРАНЕН — АНКЕТЫ ЗАПОЛНЯТСЯ В 1 КЛИК');
});

function clearStudentProfile() {
  localStorage.removeItem(STORAGE_KEYS.profile);
  updateProfilePill();
  closeProfileModal();
  showZineToast('ПРОФИЛЬ ОЧИЩЕН');
}

// ==================== МОДАЛКА: КАБИНЕТ ОРГАНИЗАТОРА ====================
async function openOrganizerModal() {
  document.getElementById('organizerModal').classList.remove('hidden');
  await refreshSummary();
  renderOrganizerDashboard();
}

function closeOrganizerModal() {
  document.getElementById('organizerModal').classList.add('hidden');
}

function renderOrganizerDashboard() {
  if (!state.summary) return;
  const s = state.summary;

  document.getElementById('organizerKpiGrid').innerHTML = `
    <div class="kpi-card theme-paper">
      <div class="stat-number" style="color: var(--electric); font-size: 28px;">${s.totalGoingCount}</div>
      <div class="stat-caption">ВСЕГО ОТМЕТОК «В ДЕЛЕ»</div>
    </div>
    <div class="kpi-card theme-lime">
      <div class="stat-number" style="font-size: 28px;">${s.confirmedCheckInsCount}</div>
      <div class="stat-caption">ЧЕК-ИН НА МЕСТЕ (NSM)</div>
    </div>
    <div class="kpi-card theme-electric">
      <div class="stat-number" style="color: var(--lime); font-size: 28px;">${s.formedTeamsCount}</div>
      <div class="stat-caption">СОБРАННЫХ КОМАНД</div>
    </div>
    <div class="kpi-card theme-ink">
      <div class="stat-number" style="color: var(--lime); font-size: 28px;">${s.tgClicksCount}</div>
      <div class="stat-caption">ПЕРЕХОДОВ В TELEGRAM</div>
    </div>
  `;

  const maxGoing = Math.max(1, ...s.categoryStats.map(c => c.goingCount));
  document.getElementById('organizerCategoryBars').innerHTML = s.categoryStats.map(c => {
    const pct = Math.round((c.goingCount / maxGoing) * 100);
    return `
      <div>
        <div style="display: flex; justify-content: space-between; font-size: 11px; font-weight: 900; margin-bottom: 4px;">
          <span>${escapeHtml(c.category)} (${c.eventCount})</span>
          <span>${c.goingCount} УЧ. / ${c.activeTeamRequests} В ПОИСКЕ</span>
        </div>
        <div class="cat-bar-track">
          <div class="cat-bar-fill" style="width: ${pct}%;"></div>
        </div>
      </div>
    `;
  }).join('');

  const selectEl = document.getElementById('orgEventSelect');
  selectEl.innerHTML = state.events.map(ev => `
    <option value="${ev.id}">${escapeHtml(ev.title)}</option>
  `).join('');

  if (state.events.length > 0) {
    loadOrganizerParticipants(selectEl.value);
  }
}

async function loadOrganizerParticipants(eventId) {
  const listEl = document.getElementById('orgParticipantsList');
  const badgeEl = document.getElementById('orgCheckInBadge');
  try {
    const participants = await apiRequest(`/api/events/${eventId}/participants`, { method: 'GET' });
    const checkedCount = participants.filter(p => p.checkedIn).length;
    badgeEl.textContent = `${checkedCount} / ${participants.length}`;

    if (participants.length === 0) {
      listEl.innerHTML = `<div style="font-size: 12px; font-weight: 700; padding: 12px; border: 2px dashed var(--ink); border-radius: 10px;">Пока нет отметок из приложения. Как только студенты нажмут «Я В ДЕЛЕ!», они появятся здесь.</div>`;
      return;
    }

    listEl.innerHTML = participants.map(p => `
      <div class="participant-row">
        <div>
          <div style="font-weight: 900; font-size: 12px;">${escapeHtml(p.studentLabel)}</div>
          <div class="font-mono" style="font-size: 11px;">${escapeHtml(p.telegram || 'без @tg')}</div>
        </div>
        <button
          type="button"
          data-event-id="${eventId}"
          data-student-id="${escapeHtml(p.studentId)}"
          data-next="${!p.checkedIn}"
          onclick="toggleParticipantCheckIn(Number(this.dataset.eventId), this.dataset.studentId, this.dataset.next === 'true')"
          class="brutal-btn ${p.checkedIn ? 'btn-lime' : 'btn-paper'} btn-sm"
        >
          ${p.checkedIn ? 'ПРИШЁЛ ✓' : 'ОТМЕТИТЬ'}
        </button>
      </div>
    `).join('');
  } catch (err) {
    listEl.innerHTML = `<div style="font-size: 12px; font-weight: 700;">${escapeHtml(err.message)}</div>`;
  }
}

async function toggleParticipantCheckIn(eventId, studentId, nextCheckedIn) {
  try {
    await apiRequest(`/api/events/${eventId}/checkin`, {
      method: 'POST',
      body: JSON.stringify({ studentId, checkedIn: nextCheckedIn })
    });
    await refreshSummary();
    await loadOrganizerParticipants(eventId);
    renderOrganizerDashboard();
  } catch (err) {
    showZineToast(err.message);
  }
}

async function refreshSummary() {
  try {
    state.summary = await apiRequest('/api/analytics/summary', { method: 'GET' });
    renderSummary();
  } catch (_) {}
}

// ==================== НАВИГАЦИЯ, ТОСТ, ХЕШ-ССЫЛКИ ====================
let toastTimer;
function showZineToast(text) {
  const toast = document.getElementById('zineToast');
  document.getElementById('zineToastText').textContent = text;
  toast.classList.add('is-visible');
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => {
    toast.classList.remove('is-visible');
  }, 3200);
}

function scrollToAfisha() {
  document.getElementById('afisha-section').scrollIntoView({ behavior: 'smooth' });
}

function handleHashDeepLink() {
  const match = /^#event-(\d+)$/.exec(window.location.hash);
  if (!match) return;
  const targetId = parseInt(match[1], 10);
  const el = document.getElementById(`event-${targetId}`);
  if (el) {
    state.highlightedEventId = targetId;
    renderEventCards();
    setTimeout(() => {
      const updatedEl = document.getElementById(`event-${targetId}`);
      if (updatedEl) updatedEl.scrollIntoView({ behavior: 'smooth', block: 'center' });
    }, 100);
  }
}

document.getElementById('heroSearchInput').addEventListener('input', function (e) {
  state.searchText = e.target.value;
  renderEventCards();
});

document.getElementById('urgentTeamToggle').addEventListener('change', function (e) {
  state.onlyUrgentTeam = e.target.checked;
  renderEventCards();
});

document.getElementById('wallSearchInput').addEventListener('input', function (e) {
  state.wallSearchText = e.target.value;
  renderTeammatesWall();
});

['teamModal', 'createEventModal', 'profileModal', 'organizerModal'].forEach(id => {
  document.getElementById(id).addEventListener('click', function (e) {
    if (e.target === this) this.classList.add('hidden');
  });
});

document.addEventListener('keydown', function (e) {
  if (e.key === 'Escape') {
    closeTeamModal();
    closeCreateEventModal();
    closeProfileModal();
    closeOrganizerModal();
  }
});

window.addEventListener('DOMContentLoaded', () => {
  updateProfilePill();
  loadBootstrap();
});
