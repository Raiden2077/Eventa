(function () {
  const api = window.EventaApi;
  const ui = window.EventaUI;
  const state = {
    data: null,
    user: null,
    category: "ВСЕ",
    search: "",
    urgentOnly: false,
    wallStatus: "Active",
    wallSearch: "",
    activeEventId: null
  };

  const els = {
    eventsGrid: document.getElementById("eventsGrid"),
    eventsEmpty: document.getElementById("eventsEmpty"),
    eventsCountLabel: document.getElementById("eventsCountLabel"),
    categoryFilters: document.getElementById("categoryFilters"),
    afishaSearch: document.getElementById("afishaSearchInput"),
    urgentToggle: document.getElementById("urgentTeamToggle"),
    wallGrid: document.getElementById("wallGrid"),
    wallEmpty: document.getElementById("wallEmpty"),
    wallSearch: document.getElementById("wallSearchInput"),
    wallTabs: document.getElementById("wallTabs"),
    wallCountLabel: document.getElementById("wallCountLabel"),
    tickerTrack: document.querySelector(".ticker-track"),
    tickerToggle: document.getElementById("tickerToggle"),
    eventModal: document.getElementById("eventModal"),
    eventModalTitle: document.getElementById("eventModalTitle"),
    eventModalTag: document.getElementById("eventModalTag"),
    eventModalBody: document.getElementById("eventModalBody"),
    teamModal: document.getElementById("teamModal"),
    teamModalList: document.getElementById("teamModalList"),
    teamForm: document.getElementById("teamRequestForm"),
    teamEventSelect: document.getElementById("teamEventSelect"),
    teamRole: document.getElementById("teamRoleInput"),
    teamBio: document.getElementById("teamBioInput"),
    teamTelegram: document.getElementById("teamTelegramInput"),
    loginLink: document.getElementById("loginLink"),
    cabinetLink: document.getElementById("cabinetLink"),
    mobileLoginLink: document.getElementById("mobileLoginLink"),
    mobileCabinetLink: document.getElementById("mobileCabinetLink"),
    headerCreateBtn: document.getElementById("headerCreateBtn"),
    heroCreateBtn: document.getElementById("heroCreateBtn"),
    navToggle: document.getElementById("navToggle"),
    siteNav: document.getElementById("siteNav"),
    toast: document.getElementById("toast"),
    dataError: document.getElementById("dataError"),
    dataErrorTitle: document.getElementById("dataErrorTitle"),
    retryLoad: document.getElementById("retryLoad"),
    campusSummary: document.getElementById("campusSummary"),
    afisha: document.getElementById("afisha"),
    wall: document.getElementById("wall"),
    statEventsCount: document.getElementById("statEventsCount"),
    statTeammatesCount: document.getElementById("statTeammatesCount"),
    statGoingTotal: document.getElementById("statGoingTotal"),
    statFormedTeams: document.getElementById("statFormedTeams")
  };

  function prefersReducedMotion() {
    return window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  }

  function cabinetCreateUrl() {
    return "/cabinet.html#create";
  }

  function renderHeader() {
    if (!els.loginLink || !els.cabinetLink) return;
    if (state.user) {
      els.loginLink.classList.add("hidden");
      els.cabinetLink.classList.remove("hidden");
      els.cabinetLink.textContent = state.user.displayName.split(",")[0] || "Кабинет";
      els.headerCreateBtn.href = cabinetCreateUrl();
      els.heroCreateBtn.href = cabinetCreateUrl();
    } else {
      els.loginLink.classList.remove("hidden");
      els.cabinetLink.classList.add("hidden");
      els.headerCreateBtn.href = ui.loginUrl("/cabinet.html#create");
      els.heroCreateBtn.href = ui.loginUrl("/cabinet.html#create");
    }

    if (els.mobileLoginLink && els.mobileCabinetLink) {
      els.mobileLoginLink.classList.toggle("hidden", Boolean(state.user));
      els.mobileCabinetLink.classList.toggle("hidden", !state.user);
    }
  }

  function statElements() {
    return [els.statEventsCount, els.statTeammatesCount, els.statGoingTotal, els.statFormedTeams].filter(Boolean);
  }

  function setStatsLoading() {
    statElements().forEach((element) => {
      element.textContent = "";
      element.classList.add("is-loading");
      element.setAttribute("aria-hidden", "true");
    });
    if (els.campusSummary) els.campusSummary.setAttribute("aria-busy", "true");
  }

  function renderStats() {
    if (!state.data) return;
    const events = state.data.events || [];
    const team = state.data.teamRequests || [];
    const summary = state.data.summary || {};
    const values = [
      [els.statEventsCount, events.length],
      [els.statTeammatesCount, team.filter((x) => x.status === "Active").length],
      [els.statGoingTotal, summary.totalRegistrations || 0],
      [els.statFormedTeams, summary.formedTeams || 0]
    ];
    values.forEach(([element, value]) => {
      if (!element) return;
      element.textContent = value;
      element.classList.remove("is-loading");
      element.removeAttribute("aria-hidden");
    });
    if (els.campusSummary) els.campusSummary.setAttribute("aria-busy", "false");
  }

  function renderStatsUnavailable() {
    statElements().forEach((element) => {
      element.textContent = "—";
      element.classList.remove("is-loading");
      element.removeAttribute("aria-hidden");
    });
    if (els.campusSummary) els.campusSummary.setAttribute("aria-busy", "false");
  }

  function skeletonCard(wall) {
    return `
      <div class="skeleton-card${wall ? " skeleton-wall" : ""}" aria-hidden="true">
        <div class="skeleton-line is-short"></div>
        <div class="skeleton-line is-title"></div>
        <div class="skeleton-line"></div>
        <div class="skeleton-line is-medium"></div>
        <div class="skeleton-line is-pill"></div>
        <div class="skeleton-line is-button"></div>
      </div>
    `;
  }

  function renderSkeletons() {
    setStatsLoading();
    if (els.eventsGrid) {
      els.eventsGrid.setAttribute("aria-busy", "true");
      els.eventsGrid.innerHTML = Array.from({ length: 3 }, () => skeletonCard(false)).join("");
    }
    if (els.wallGrid) {
      els.wallGrid.setAttribute("aria-busy", "true");
      els.wallGrid.innerHTML = Array.from({ length: 3 }, () => skeletonCard(true)).join("");
    }
    if (els.eventsEmpty) els.eventsEmpty.classList.add("hidden");
    if (els.wallEmpty) els.wallEmpty.classList.add("hidden");
    if (els.eventsCountLabel) els.eventsCountLabel.textContent = "Загружаем…";
    if (els.wallCountLabel) els.wallCountLabel.textContent = "Загружаем…";
    if (els.dataError) els.dataError.hidden = true;
    if (els.afisha) els.afisha.hidden = false;
    if (els.wall) els.wall.hidden = false;
  }

  function showDataError() {
    if (els.eventsGrid) {
      els.eventsGrid.setAttribute("aria-busy", "false");
      els.eventsGrid.innerHTML = "";
    }
    if (els.wallGrid) {
      els.wallGrid.setAttribute("aria-busy", "false");
      els.wallGrid.innerHTML = "";
    }
    if (els.eventsEmpty) els.eventsEmpty.classList.add("hidden");
    if (els.wallEmpty) els.wallEmpty.classList.add("hidden");
    if (els.eventsCountLabel) els.eventsCountLabel.textContent = "Данные недоступны";
    if (els.wallCountLabel) els.wallCountLabel.textContent = "Данные недоступны";
    if (els.afisha) els.afisha.hidden = true;
    if (els.wall) els.wall.hidden = true;
    renderStatsUnavailable();
    if (els.dataError) els.dataError.hidden = false;
    if (els.dataErrorTitle) els.dataErrorTitle.focus({ preventScroll: true });
  }

  function markDataReady() {
    if (els.dataError) els.dataError.hidden = true;
    if (els.afisha) els.afisha.hidden = false;
    if (els.wall) els.wall.hidden = false;
    if (els.eventsGrid) els.eventsGrid.setAttribute("aria-busy", "false");
    if (els.wallGrid) els.wallGrid.setAttribute("aria-busy", "false");
  }

  function renderCategories() {
    if (!els.categoryFilters || !state.data) return;
    const categories = ["ВСЕ"].concat(state.data.categories || []);
    els.categoryFilters.innerHTML = categories.map((category) => `
      <button class="chip ${state.category === category ? "is-active" : ""}" type="button" data-category="${ui.escapeHtml(category)}" aria-pressed="${state.category === category ? "true" : "false"}">
        ${ui.escapeHtml(category)}
      </button>
    `).join("");
  }

  function eventMatches(event) {
    if (state.category !== "ВСЕ" && event.category !== state.category) return false;
    if (state.urgentOnly && !event.needTeam && !event.activeTeamCount) return false;
    if (state.search) {
      const haystack = [event.title, event.location, event.description, event.organizer]
        .join(" ")
        .toLowerCase();
      if (!haystack.includes(state.search.toLowerCase())) return false;
    }
    return true;
  }

  function coverKey(category) {
    const value = String(category || "").toLowerCase();
    if (value.includes("хакатон")) return "hackathon";
    if (value.includes("тус") || value.includes("клуб")) return "party";
    if (value.includes("спорт")) return "sport";
    if (value.includes("лекц") || value.includes("наук")) return "science";
    if (value.includes("кино")) return "cinema";
    if (value.includes("волонт")) return "volunteer";
    return "party";
  }

  function eventCover(category) {
    return `<svg class="event-cover" viewBox="0 0 320 180" aria-hidden="true" focusable="false"><use href="#cover-${coverKey(category)}"></use></svg>`;
  }

  function renderEvents() {
    if (!els.eventsGrid || !state.data) return;
    const events = (state.data.events || []).filter(eventMatches);
    els.eventsCountLabel.textContent = `${events.length} ${plural(events.length, "событие", "события", "событий")}`;
    els.eventsEmpty.classList.toggle("hidden", events.length > 0);

    els.eventsGrid.innerHTML = events.map((event) => {
      const goingClass = event.isGoing ? "btn-lime" : "btn-electric";
      const status = event.status !== "Published"
        ? `<span class="event-status ${event.status.toLowerCase()}">${statusLabel(event.status)}</span>`
        : "";
      const teamTag = event.activeTeamCount
        ? `<span class="tag tag-lime">${event.activeTeamCount} ищут тиму</span>`
        : event.needTeam
          ? `<span class="tag tag-hot">нужна тима</span>`
          : "";

      return `
        <article class="event-card" data-event-id="${event.id}">
          ${eventCover(event.category)}
          <div class="event-card-top">
            <div class="event-date">${ui.escapeHtml(ui.formatDay(event.startsAt))}<small>${ui.escapeHtml(ui.formatTime(event.startsAt))}</small></div>
            <span class="event-category">${ui.escapeHtml(event.category)}</span>
          </div>
          ${status}
          <h3>${ui.escapeHtml(event.title)}</h3>
          <div class="event-meta">
            <span>${ui.icon("pin")}${ui.escapeHtml(event.location)}</span>
            <span>${ui.icon("user")}${ui.escapeHtml(event.organizer)}</span>
          </div>
          <p class="event-desc">${ui.escapeHtml(event.description || "Без описания — приходи и узнаешь.")}</p>
          <div class="event-tags">${teamTag}</div>
          <div class="event-footer">
            <span class="event-going">${event.goingCount} ${plural(event.goingCount, "идёт", "идут", "идут")}${event.checkedInCount ? ` · ${event.checkedInCount} пришли` : ""}</span>
            <div class="event-actions">
              <button class="btn btn-ghost" type="button" data-action="details" data-id="${event.id}">Подробнее</button>
              <button class="btn ${goingClass}" type="button" data-action="going" data-id="${event.id}">${event.isGoing ? `Я в деле ${ui.icon("check")}` : "Я в деле"}</button>
            </div>
          </div>
        </article>
      `;
    }).join("");
  }

  function wallMatches(request) {
    if (state.wallStatus !== "all" && request.status !== state.wallStatus) return false;
    if (state.wallSearch) {
      const haystack = [request.roleTag, request.bio, request.telegram, request.eventTitle, request.author]
        .join(" ")
        .toLowerCase();
      if (!haystack.includes(state.wallSearch.toLowerCase())) return false;
    }
    return true;
  }

  function renderWall() {
    if (!els.wallGrid || !state.data) return;
    const requests = (state.data.teamRequests || []).filter(wallMatches);
    if (els.wallCountLabel) {
      els.wallCountLabel.textContent = `${requests.length} ${plural(requests.length, "анкета", "анкеты", "анкет")}`;
    }
    els.wallEmpty.classList.toggle("hidden", requests.length > 0);
    els.wallGrid.innerHTML = requests.map((request) => {
      const telegram = String(request.telegram || "").replace(/^@/, "");
      const contact = telegram
        ? `<a class="btn btn-lime" href="https://t.me/${encodeURIComponent(telegram)}" target="_blank" rel="noopener noreferrer">Написать</a>`
        : `<span class="tag">Без Telegram</span>`;

      return `
        <article class="wall-card" data-team-id="${request.id}">
          <div class="wall-card-head">
            <h3 class="wall-role">${ui.escapeHtml(request.roleTag)}</h3>
            <span class="wall-status ${request.status === "Found" ? "found" : ""}">${request.status === "Found" ? "Тима собрана" : "Ищут тиму"}</span>
          </div>
          <div class="wall-event">${ui.escapeHtml(request.eventTitle)}</div>
          <p class="wall-bio">${ui.escapeHtml(request.bio)}</p>
          <div class="wall-footer">
            <span class="wall-author">${ui.escapeHtml(request.author)}</span>
            ${contact}
          </div>
        </article>
      `;
    }).join("");
  }

  function renderTeamModalList(eventId) {
    if (!els.teamModalList || !state.data) return;
    const requests = (state.data.teamRequests || []).filter((request) =>
      request.status === "Active" && (!eventId || request.eventId === Number(eventId))
    );

    els.teamModalList.innerHTML = requests.length
      ? requests.map((request) => {
          const telegram = String(request.telegram || "").replace(/^@/, "");
          return `
            <div class="team-mini">
              <div>
                <strong>${ui.escapeHtml(request.roleTag)}</strong>
                <small>${ui.escapeHtml(request.author)} · ${ui.escapeHtml(request.eventTitle)}</small>
              </div>
              ${telegram ? `<a href="https://t.me/${encodeURIComponent(telegram)}" target="_blank" rel="noopener noreferrer">@${ui.escapeHtml(telegram)}</a>` : ""}
            </div>
          `;
        }).join("")
      : `<p class="field-hint">Пока никто не ищет тиму на это событие. Будь первым.</p>`;
  }

  function fillTeamEventSelect(selectedId) {
    if (!els.teamEventSelect || !state.data) return;
    const events = (state.data.events || []).filter((event) => event.status === "Published");
    els.teamEventSelect.innerHTML = events.map((event) => `
      <option value="${event.id}" ${Number(selectedId) === event.id ? "selected" : ""}>
        ${ui.escapeHtml(event.title)} · ${ui.escapeHtml(ui.formatDay(event.startsAt))}
      </option>
    `).join("");
  }

  function renderTeamForm() {
    if (!els.teamForm) return;
    const formCard = els.teamForm;
    if (!state.user) {
      formCard.innerHTML = `
        <div class="form-head"><span class="live-pill">нужен вход</span><strong>Войди, чтобы повесить анкету</strong></div>
        <p class="field-hint">Так на стене будут только живые студенты, а не анонимные боты.</p>
        <a class="btn btn-electric btn-block" href="${ui.loginUrl("/#wall")}">Войти и продолжить</a>
      `;
      return;
    }

    formCard.innerHTML = `
      <div class="form-head">
        <span class="live-pill">+ новая анкета</span>
        <strong>Вписаться в поиск тимы</strong>
      </div>
      <div class="form-grid">
        <label class="field">
          <span>Куда идём</span>
          <select id="teamEventSelect" required></select>
        </label>
        <label class="field">
          <span>Кого ищешь / роль</span>
          <input id="teamRoleInput" type="text" maxlength="80" required placeholder="Напр.: бэкендер на хакатон" />
        </label>
      </div>
      <label class="field">
        <span>Пара слов о себе</span>
        <textarea id="teamBioInput" rows="3" maxlength="400" required placeholder="Пишу на C#, тащу пиццу и питч. Ищу фронт и дизайн."></textarea>
      </label>
      <label class="field">
        <span>Твой Telegram</span>
        <input id="teamTelegramInput" type="text" maxlength="40" required placeholder="@username" />
      </label>
      <button class="btn btn-lime btn-block" type="submit">Закинуть анкету ${ui.icon("flame")}</button>
    `;

    els.teamEventSelect = document.getElementById("teamEventSelect");
    els.teamRole = document.getElementById("teamRoleInput");
    els.teamBio = document.getElementById("teamBioInput");
    els.teamTelegram = document.getElementById("teamTelegramInput");
    fillTeamEventSelect(state.activeEventId);
    bindTeamForm();
  }

  function bindTeamForm() {
    if (!els.teamForm || els.teamForm.dataset.bound === "1") return;
    els.teamForm.dataset.bound = "1";
    els.teamForm.addEventListener("submit", async (event) => {
      event.preventDefault();
      if (!state.user) {
        window.location.href = ui.loginUrl("/#wall");
        return;
      }

      const button = els.teamForm.querySelector("button[type=submit]");
      button.disabled = true;
      try {
        await api.post("/api/team-requests", {
          eventId: Number(els.teamEventSelect.value),
          roleTag: els.teamRole.value.trim(),
          bio: els.teamBio.value.trim(),
          telegram: els.teamTelegram.value.trim()
        });
        ui.toast("Анкета на стене. Теперь тебя найдут.");
        els.teamForm.reset();
        await loadData();
        renderTeamModalList(els.teamEventSelect.value);
      } catch (error) {
        ui.toast(error.message, true);
      } finally {
        button.disabled = false;
      }
    });
  }

  function openTeamModal(eventId) {
    state.activeEventId = eventId ? Number(eventId) : null;
    fillTeamEventSelect(state.activeEventId);
    renderTeamModalList(state.activeEventId);
    renderTeamForm();
    openModal(els.teamModal);
  }

  function openEventModal(eventId) {
    if (!state.data) return;
    const event = state.data.events.find((item) => item.id === Number(eventId));
    if (!event) return;

    els.eventModalTitle.textContent = event.title;
    els.eventModalTag.textContent = `${event.category} · ${ui.formatDate(event.startsAt)}`;
    const requests = (state.data.teamRequests || []).filter((request) =>
      request.eventId === event.id && request.status === "Active"
    );

    els.eventModalBody.innerHTML = `
      <div class="detail-grid">
        <div class="detail-box"><small>Когда</small><strong>${ui.escapeHtml(ui.formatDate(event.startsAt))}</strong></div>
        <div class="detail-box"><small>Где</small><strong>${ui.escapeHtml(event.location)}</strong></div>
        <div class="detail-box"><small>Организатор</small><strong>${ui.escapeHtml(event.organizer)}</strong></div>
        <div class="detail-box"><small>Участие</small><strong>${event.goingCount} ${plural(event.goingCount, "человек", "человека", "человек")}${event.capacity ? ` из ${event.capacity}` : ""}</strong></div>
      </div>
      <p class="detail-description">${ui.escapeHtml(event.description || "Описание скоро появится.")}</p>
      <div class="form-row">
        <button class="btn ${event.isGoing ? "btn-lime" : "btn-electric"}" type="button" data-action="going" data-id="${event.id}">${event.isGoing ? `Я в деле ${ui.icon("check")}` : "Я в деле"}</button>
        <button class="btn btn-ghost" type="button" data-action="team-from-event" data-id="${event.id}">Найти тиму</button>
      </div>
      <h4>Кто ищет тиму на это событие</h4>
      <div class="team-modal-list">
        ${requests.length ? requests.map((request) => {
          const telegram = String(request.telegram || "").replace(/^@/, "");
          return `
            <div class="team-mini">
              <div><strong>${ui.escapeHtml(request.roleTag)}</strong><small>${ui.escapeHtml(request.author)}</small></div>
              ${telegram ? `<a href="https://t.me/${encodeURIComponent(telegram)}" target="_blank" rel="noopener noreferrer">@${ui.escapeHtml(telegram)}</a>` : ""}
            </div>
          `;
        }).join("") : `<p class="field-hint">Пока никого. Закинь свою анкету первой.</p>`}
      </div>
    `;

    openModal(els.eventModal);
  }

  async function toggleGoing(eventId) {
    if (!state.user) {
      window.location.href = ui.loginUrl("/#afisha");
      return;
    }

    try {
      const modalWasOpen = !els.eventModal.classList.contains("hidden");
      await api.post(`/api/events/${eventId}/going`);
      ui.toast("Отметка обновлена. Увидимся на движе!");
      await loadData();
      if (modalWasOpen) {
        openEventModal(eventId);
        const freshTrigger = els.eventsGrid.querySelector(`[data-action="details"][data-id="${eventId}"]`);
        if (freshTrigger) els.eventModal._returnFocus = freshTrigger;
        const modalButton = els.eventModalBody.querySelector(`[data-action="going"][data-id="${eventId}"]`);
        if (modalButton) modalButton.focus({ preventScroll: true });
      } else {
        const gridButton = els.eventsGrid.querySelector(`[data-action="going"][data-id="${eventId}"]`);
        if (gridButton) requestAnimationFrame(() => gridButton.focus({ preventScroll: true }));
      }
    } catch (error) {
      ui.toast(error.message, true);
    }
  }

  function setBackgroundInert(inert) {
    document.querySelectorAll(".site-header, .site-footer, .ticker, main, .cabinet-header").forEach((element) => {
      if (inert) {
        element.setAttribute("inert", "");
      } else {
        element.removeAttribute("inert");
      }
    });
  }

  function focusableIn(modal) {
    return [...modal.querySelectorAll("button:not([disabled]), a[href], input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex='-1'])")]
      .filter((element) => element.offsetParent !== null);
  }

  function openModal(modal) {
    if (!modal) return;
    if (modal.classList.contains("hidden")) {
      modal._returnFocus = document.activeElement;
    }
    modal.classList.remove("hidden");
    document.body.classList.add("modal-open");
    setBackgroundInert(true);
    const focusable = focusableIn(modal);
    if (focusable.length) focusable[0].focus();
  }

  function closeModal(modal) {
    if (!modal) return;
    modal.classList.add("hidden");
    if (!document.querySelector(".modal:not(.hidden)")) {
      document.body.classList.remove("modal-open");
      setBackgroundInert(false);
      if (modal._returnFocus && typeof modal._returnFocus.focus === "function") {
        modal._returnFocus.focus();
      }
    }
  }

  function closeAllModals() {
    const open = [...document.querySelectorAll(".modal:not(.hidden)")];
    open.forEach((modal) => modal.classList.add("hidden"));
    document.body.classList.remove("modal-open");
    setBackgroundInert(false);
    const last = open[open.length - 1];
    if (last && last._returnFocus && typeof last._returnFocus.focus === "function") {
      last._returnFocus.focus();
    }
  }

  function statusLabel(status) {
    return {
      Draft: "Черновик",
      Pending: "На модерации",
      Published: "Опубликовано",
      Rejected: "Отклонено",
      Archived: "В архиве"
    }[status] || status;
  }

  function plural(number, one, few, many) {
    const mod10 = number % 10;
    const mod100 = number % 100;
    if (mod10 === 1 && mod100 !== 11) return one;
    if (mod10 >= 2 && mod10 <= 4 && (mod100 < 12 || mod100 > 14)) return few;
    return many;
  }

  async function loadData() {
    state.data = await api.get("/api/bootstrap");
    state.user = state.data.currentUser;
    markDataReady();
    renderHeader();
    renderStats();
    renderCategories();
    renderEvents();
    renderWall();
    fillTeamEventSelect(state.activeEventId);
  }

  function bindEvents() {
    document.querySelectorAll("[data-open-team]").forEach((button) => {
      button.addEventListener("click", () => openTeamModal(null));
    });

    if (els.categoryFilters) {
      els.categoryFilters.addEventListener("click", (event) => {
        const chip = event.target.closest("[data-category]");
        if (!chip) return;
        state.category = chip.dataset.category;
        els.categoryFilters.querySelectorAll("[data-category]").forEach((button) => {
          const active = button.dataset.category === state.category;
          button.classList.toggle("is-active", active);
          button.setAttribute("aria-pressed", active ? "true" : "false");
        });
        renderEvents();
      });
    }

    if (els.afishaSearch) {
      els.afishaSearch.addEventListener("input", ui.debounce(() => {
        state.search = els.afishaSearch.value.trim();
        renderEvents();
      }, 180));
    }

    if (els.urgentToggle) {
      els.urgentToggle.addEventListener("change", () => {
        state.urgentOnly = els.urgentToggle.checked;
        renderEvents();
      });
    }

    const reset = document.getElementById("resetFiltersBtn");
    if (reset) {
      reset.addEventListener("click", () => {
        state.category = "ВСЕ";
        state.search = "";
        state.urgentOnly = false;
        if (els.afishaSearch) els.afishaSearch.value = "";
        if (els.urgentToggle) els.urgentToggle.checked = false;
        renderCategories();
        renderEvents();
      });
    }

    if (els.wallTabs) {
      els.wallTabs.addEventListener("click", (event) => {
        const button = event.target.closest("[data-wall-status]");
        if (!button) return;
        state.wallStatus = button.dataset.wallStatus;
        els.wallTabs.querySelectorAll(".seg-btn").forEach((item) => {
          item.classList.toggle("is-active", item === button);
          item.setAttribute("aria-pressed", item === button ? "true" : "false");
        });
        renderWall();
      });
    }

    if (els.wallSearch) {
      els.wallSearch.addEventListener("input", ui.debounce(() => {
        state.wallSearch = els.wallSearch.value.trim();
        renderWall();
      }, 180));
    }

    if (els.eventsGrid) {
      els.eventsGrid.addEventListener("click", (event) => {
        const button = event.target.closest("[data-action]");
        if (!button) return;
        const id = Number(button.dataset.id);
        if (button.dataset.action === "details") openEventModal(id);
        if (button.dataset.action === "going") toggleGoing(id);
      });
    }

    if (els.eventModalBody) {
      els.eventModalBody.addEventListener("click", (event) => {
        const button = event.target.closest("[data-action]");
        if (!button) return;
        const id = Number(button.dataset.id);
        if (button.dataset.action === "going") toggleGoing(id);
        if (button.dataset.action === "team-from-event") {
          closeModal(els.eventModal);
          openTeamModal(id);
        }
      });
    }

    document.querySelectorAll("[data-close-modal]").forEach((button) => {
      button.addEventListener("click", () => closeModal(button.closest(".modal")));
    });

    document.querySelectorAll(".modal").forEach((modal) => {
      modal.addEventListener("click", (event) => {
        if (event.target === modal) closeModal(modal);
      });
    });

    document.addEventListener("keydown", (event) => {
      if (event.key === "Escape") {
        closeAllModals();
        return;
      }
      if (event.key !== "Tab") return;
      const modal = document.querySelector(".modal:not(.hidden)");
      if (!modal) return;
      const focusable = focusableIn(modal);
      if (!focusable.length) {
        event.preventDefault();
        return;
      }
      const first = focusable[0];
      const last = focusable[focusable.length - 1];
      if (!modal.contains(document.activeElement)) {
        event.preventDefault();
        first.focus();
        return;
      }
      if (event.shiftKey && document.activeElement === first) {
        event.preventDefault();
        last.focus();
      } else if (!event.shiftKey && document.activeElement === last) {
        event.preventDefault();
        first.focus();
      }
    });

    const heroSearch = document.getElementById("heroSearchForm");
    if (heroSearch) {
      heroSearch.addEventListener("submit", (event) => {
        event.preventDefault();
        state.search = document.getElementById("heroSearchInput").value.trim();
        if (els.afishaSearch) els.afishaSearch.value = state.search;
        renderEvents();
        document.getElementById("afisha").scrollIntoView({ behavior: prefersReducedMotion() ? "auto" : "smooth" });
      });
    }

    if (els.retryLoad) {
      els.retryLoad.addEventListener("click", retryLoad);
    }

    if (els.navToggle) {
      els.navToggle.addEventListener("click", () => {
        const open = els.siteNav.classList.toggle("is-open");
        els.navToggle.setAttribute("aria-expanded", open ? "true" : "false");
        els.navToggle.setAttribute("aria-label", open ? "Закрыть меню" : "Открыть меню");
      });
    }

    document.querySelectorAll(".site-nav a").forEach((link) => {
      link.addEventListener("click", () => {
        els.siteNav.classList.remove("is-open");
        els.navToggle.setAttribute("aria-expanded", "false");
        els.navToggle.setAttribute("aria-label", "Открыть меню");
      });
    });

    if (els.tickerToggle && els.tickerTrack) {
      els.tickerToggle.addEventListener("click", () => {
        const paused = els.tickerTrack.classList.toggle("is-paused");
        els.tickerToggle.setAttribute("aria-pressed", paused ? "true" : "false");
        els.tickerToggle.setAttribute("aria-label", paused ? "Запустить бегущую строку" : "Пауза бегущей строки");
      });
    }
  }

  async function retryLoad() {
    const button = els.retryLoad;
    if (button) {
      button.disabled = true;
      button.textContent = "Загружаем…";
    }
    renderSkeletons();
    try {
      await loadData();
      ui.toast("Кампус снова на связи.");
    } catch (error) {
      showDataError();
      ui.toast(error.message, true);
    } finally {
      if (button) {
        button.disabled = false;
        button.textContent = "Повторить";
      }
    }
  }

  async function init() {
    bindEvents();
    renderSkeletons();
    try {
      await loadData();
    } catch (error) {
      showDataError();
      ui.toast(error.message, true);
    }
  }

  document.addEventListener("DOMContentLoaded", init);
})();
