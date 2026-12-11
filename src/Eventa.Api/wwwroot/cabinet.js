(function () {
  const api = window.EventaApi;
  const ui = window.EventaUI;
  const state = {
    data: null,
    user: null,
    myEvents: [],
    myTeams: [],
    organizerEvents: [],
    organizerPage: { page: 1, pageSize: 20, total: 0 },
    adminUsers: [],
    adminUsersPage: { page: 1, pageSize: 20, total: 0 },
    adminDepartment: null,
    participants: [],
    selectedEventId: null
  };

  const els = {
    nav: document.getElementById("cabinetNav"),
    avatar: document.getElementById("userAvatar"),
    userName: document.getElementById("userName"),
    userMeta: document.getElementById("userMeta"),
    greetingName: document.getElementById("greetingName"),
    greetingMeta: document.getElementById("greetingMeta"),
    statMyEvents: document.getElementById("statMyEvents"),
    statMyTeams: document.getElementById("statMyTeams"),
    statCheckins: document.getElementById("statCheckins"),
    statRole: document.getElementById("statRole"),
    overviewEvents: document.getElementById("overviewEvents"),
    createForm: document.getElementById("createEventForm"),
    createCategory: document.getElementById("createCategory"),
    myEventsList: document.getElementById("myEventsList"),
    myTeamsList: document.getElementById("myTeamsList"),
    organizerEventsList: document.getElementById("organizerEventsList"),
    organizerEventsPager: document.getElementById("organizerEventsPager"),
    organizerEventSelect: document.getElementById("organizerEventSelect"),
    organizerParticipantsList: document.getElementById("organizerParticipantsList"),
    organizerCheckinBadge: document.getElementById("organizerCheckinBadge"),
    adminUsersBody: document.getElementById("adminUsersBody"),
    adminUsersPager: document.getElementById("adminUsersPager"),
    adminPendingList: document.getElementById("adminPendingList"),
    departmentForm: document.getElementById("departmentForm"),
    departmentName: document.getElementById("departmentName"),
    departmentUniversity: document.getElementById("departmentUniversity"),
    departmentInvite: document.getElementById("departmentInvite"),
    profileGrid: document.getElementById("profileGrid"),
    telegramStatus: document.getElementById("telegramStatus"),
    telegramLinkSlot: document.getElementById("telegramLinkSlot"),
    unlinkTelegramBtn: document.getElementById("unlinkTelegramBtn"),
    logoutBtn: document.getElementById("logoutBtn"),
    logoutBtnBottom: document.getElementById("logoutBtnBottom")
  };

  function isAdmin() {
    return Boolean(state.user && state.user.roles.includes("DepartmentAdmin"));
  }

  function isOrganizer() {
    return Boolean(state.user && (state.user.roles.includes("Organizer") || isAdmin()));
  }

  function roleLabel() {
    if (!state.user) return "нет";
    if (isAdmin()) return "Админ";
    if (state.user.roles.includes("Organizer")) return "Организатор";
    return "Студент";
  }

  function showSection(name, options) {
    const settings = options || {};
    const requested = name;
    const allowed = ["overview", "create", "my-events", "my-teams", "profile"];
    const roleRestricted = (requested === "organizer" && !isOrganizer()) || (requested === "admin" && !isAdmin());
    const unknown = !allowed.includes(requested) && requested !== "organizer" && requested !== "admin";
    const fallback = roleRestricted || unknown;

    if (fallback) {
      name = "overview";
      ui.toast(
        roleRestricted ? "Этот раздел недоступен для твоей роли." : "Такого раздела нет, открыли обзор.",
        true
      );
    }

    document.querySelectorAll(".cabinet-section").forEach((section) => {
      section.classList.toggle("is-active", section.id === `section-${name}`);
    });

    els.nav.querySelectorAll("[data-section]").forEach((button) => {
      const active = button.dataset.section === name;
      button.classList.toggle("is-active", active);
      if (active) {
        button.setAttribute("aria-current", "page");
      } else {
        button.removeAttribute("aria-current");
      }
    });

    if (window.location.hash !== `#${name}`) {
      const state = { section: name };
      if (!fallback && settings.history !== false) {
        history.pushState(state, "", `#${name}`);
      } else {
        history.replaceState(state, "", `#${name}`);
      }
    }

    if (name === "create") {
      setCreateMin();
    }

    if (name === "organizer" && state.organizerEvents.length === 0 && state.organizerPage.total === 0) {
      loadOrganizerPage(1, false).catch((error) => ui.toast(error.message, true));
    }
  }

  function renderHeader() {
    els.avatar.textContent = ui.initials(state.user.displayName);
    els.userName.textContent = state.user.displayName;
    els.userMeta.textContent = [state.user.groupName, roleLabel()].filter(Boolean).join(" · ");
    els.greetingName.textContent = state.user.displayName.split(",")[0];
    els.greetingMeta.textContent = `Ты в кабинете кафедры «${state.data.department.name}». Смотри, что происходит, и не теряй свой движ.`;
    els.statRole.textContent = roleLabel();

    els.nav.querySelectorAll("[data-role]").forEach((button) => {
      const role = button.dataset.role;
      const visible = role === "admin" ? isAdmin() : isOrganizer();
      button.classList.toggle("hidden", !visible);
    });
  }

  function renderOverview() {
    els.statMyEvents.textContent = state.myEvents.length;
    els.statMyTeams.textContent = state.myTeams.length;
    els.statCheckins.textContent = state.data.summary.confirmedCheckIns;
    const next = (state.myEvents.length ? state.myEvents : state.data.events)
      .slice()
      .sort((a, b) => new Date(a.startsAt) - new Date(b.startsAt))
      .slice(0, 4);

    els.overviewEvents.innerHTML = next.length
      ? next.map((event) => `
        <div class="list-item">
          <div>
            <strong>${ui.escapeHtml(event.title)}</strong>
            <small>${ui.escapeHtml(ui.formatDate(event.startsAt, { full: true }))} · ${ui.escapeHtml(event.location)}</small>
          </div>
          <span class="tag ${event.isGoing ? "tag-lime" : ""}">${event.isGoing ? "ты в деле" : event.category}</span>
        </div>
      `).join("")
      : `<p class="field-hint">Пока пусто. Загляни в афишу и выбери первый движ.</p>`;
  }

  function renderCreateCategories() {
    if (!els.createCategory) return;
    els.createCategory.innerHTML = (state.data.categories || [])
      .map((category) => `<option value="${ui.escapeHtml(category)}">${ui.escapeHtml(category)}</option>`)
      .join("");
  }

  function renderMyEvents() {
    els.myEventsList.innerHTML = state.myEvents.length
      ? state.myEvents.map((event) => `
        <div class="list-item">
          <div>
            <strong>${ui.escapeHtml(event.title)}</strong>
            <small>${ui.escapeHtml(ui.formatDate(event.startsAt, { full: true }))} · ${ui.escapeHtml(event.location)} · ${event.goingCount} идут</small>
          </div>
          <div class="list-item-actions">
            <a class="btn btn-ghost" href="/#afisha">Открыть</a>
            <button class="btn btn-danger" type="button" data-action="cancel-going" data-id="${event.id}" aria-label="Отменить участие в событии «${ui.escapeHtml(event.title)}»">Отменить</button>
          </div>
        </div>
      `).join("")
      : `<p class="field-hint">Ты пока никуда не записался. Самое время исправить.</p>`;
  }

  function renderMyTeams() {
    els.myTeamsList.innerHTML = state.myTeams.length
      ? state.myTeams.map((request) => {
          const actions = [];
          if (request.status === "Active") {
            actions.push(`<button class="btn btn-lime" type="button" data-action="team-found" data-id="${request.id}">Тима собрана</button>`);
          }
          if (request.status === "Found") {
            actions.push(`<button class="btn btn-ghost" type="button" data-action="team-active" data-id="${request.id}">Вернуть в поиск</button>`);
          }
          actions.push(`<button class="btn btn-danger" type="button" data-action="team-delete" data-id="${request.id}" aria-label="Удалить анкету «${ui.escapeHtml(request.roleTag)}»">Удалить</button>`);

          return `
            <div class="list-item">
              <div>
                <strong>${ui.escapeHtml(request.roleTag)}</strong>
                <small>${ui.escapeHtml(request.eventTitle)} · ${request.status === "Found" ? "тима собрана" : "ищет тиму"}</small>
              </div>
              <div class="list-item-actions">${actions.join("")}</div>
            </div>
          `;
        }).join("")
      : `<p class="field-hint">У тебя пока нет анкет на стене. Повесь стикер: тебя найдут.</p>`;
  }

  function renderOrganizerEvents() {
    els.organizerEventsList.innerHTML = state.organizerEvents.length
      ? state.organizerEvents.map((event) => `
        <div class="list-item">
          <div>
            <strong>${ui.escapeHtml(event.title)}</strong>
            <small>${ui.escapeHtml(ui.formatDate(event.startsAt, { full: true }))} · ${event.goingCount} идут · ${event.checkedInCount} пришли</small>
          </div>
          <div class="list-item-actions">
            <button class="btn btn-electric" type="button" data-action="participants" data-id="${event.id}" aria-label="Участники события «${ui.escapeHtml(event.title)}»">Участники</button>
            <button class="btn btn-danger" type="button" data-action="event-delete" data-id="${event.id}" aria-label="Удалить событие «${ui.escapeHtml(event.title)}»">Удалить</button>
          </div>
        </div>
      `).join("")
      : `<p class="field-hint">У тебя пока нет своих событий. Создай первое: это займёт минуту.</p>`;

    const options = state.organizerEvents
      .map((event) => `<option value="${event.id}">${ui.escapeHtml(event.title)} · ${ui.escapeHtml(ui.formatDate(event.startsAt, { full: true }))}</option>`)
      .join("");
    els.organizerEventSelect.innerHTML = options || `<option value="">Нет событий</option>`;
    if (state.selectedEventId && state.organizerEvents.some((event) => event.id === state.selectedEventId)) {
      els.organizerEventSelect.value = String(state.selectedEventId);
    }
  }

  function renderParticipants() {
    const checked = state.participants.filter((participant) => participant.status === "CheckedIn").length;
    els.organizerCheckinBadge.textContent = `${checked} / ${state.participants.length}`;
    els.organizerParticipantsList.innerHTML = state.participants.length
      ? state.participants.map((participant) => `
        <div class="participant-row">
          <div>
            <strong>${ui.escapeHtml(participant.displayName)}</strong>
            <small>${ui.escapeHtml(participant.groupName || "Без группы")}${participant.telegramUsername ? ` · @${ui.escapeHtml(participant.telegramUsername.replace(/^@/, ""))}` : ""}</small>
          </div>
          <button class="btn ${participant.status === "CheckedIn" ? "btn-lime" : "btn-ghost"}" type="button" data-action="checkin" data-user-id="${participant.userId}" data-checked="${participant.status === "CheckedIn" ? "false" : "true"}">
            ${participant.status === "CheckedIn" ? `Пришёл ${ui.icon("check")}` : "Отметить"}
          </button>
        </div>
      `).join("")
      : `<p class="field-hint">На это событие пока никто не записался.</p>`;
  }

  function renderAdminUsers() {
    els.adminUsersBody.innerHTML = state.adminUsers.map((user) => {
      const isSelf = String(user.id) === String(state.user.id);
      const previousRole = user.roles.includes("DepartmentAdmin")
        ? "DepartmentAdmin"
        : user.roles.includes("Organizer")
          ? "Organizer"
          : "Student";
      const isBlocked = user.status === "Blocked";
      const statusAction = isBlocked ? "Разблокировать" : "Заблокировать";
      return `
      <tr>
        <td data-label="Студент">
          <strong>${ui.escapeHtml(user.displayName)}</strong>${isSelf ? ' <span class="tag tag-lime">это ты</span>' : ""}
          <br /><small>${ui.escapeHtml(user.email)}</small>
        </td>
        <td data-label="Группа">${ui.escapeHtml(user.groupName || "нет")}</td>
        <td data-label="Роль">
          <select data-role-select="${user.id}" data-previous-role="${previousRole}" aria-label="Роль пользователя ${ui.escapeHtml(user.displayName)}" ${isSelf ? "disabled" : ""}>
            ${["Student", "Organizer", "DepartmentAdmin"].map((role) => `
              <option value="${role}" ${user.roles.includes(role) ? "selected" : ""}>${roleLabelFor(role)}</option>
            `).join("")}
          </select>
        </td>
        <td data-label="Статус"><span class="tag ${isBlocked ? "tag-hot" : "tag-lime"}">${isBlocked ? "Заблокирован" : "Активен"}</span></td>
        <td data-label="Действия">
          <button class="btn ${isBlocked ? "btn-lime" : "btn-danger"}" type="button" data-action="user-status" data-id="${user.id}" data-status="${isBlocked ? "Active" : "Blocked"}" aria-label="${statusAction} пользователя ${ui.escapeHtml(user.displayName)}" ${isSelf ? "disabled" : ""}>
            ${statusAction}
          </button>
        </td>
      </tr>
    `;
    }).join("");
  }

  function roleLabelFor(role) {
    return { Student: "Студент", Organizer: "Организатор", DepartmentAdmin: "Админ" }[role] || role;
  }

  function normalizePage(data, pageSize) {
    if (Array.isArray(data)) {
      return { items: data, total: data.length, page: 1, pageSize: pageSize || Math.max(data.length, 1) };
    }
    return {
      items: Array.isArray(data.items) ? data.items : [],
      total: Number(data.total) || 0,
      page: Number(data.page) || 1,
      pageSize: Number(data.pageSize) || pageSize || 20
    };
  }

  function renderPager(pager, meta) {
    if (!pager) return;
    const pages = Math.max(1, Math.ceil(meta.total / meta.pageSize));
    pager.hidden = pages <= 1;
    const status = pager.querySelector(".pager-status");
    if (status) status.textContent = `${meta.page} из ${pages}`;
    const previous = pager.querySelector('[data-page="prev"]');
    const next = pager.querySelector('[data-page="next"]');
    if (previous) previous.disabled = meta.page <= 1;
    if (next) next.disabled = meta.page >= pages;
  }

  function focusPager(pager) {
    requestAnimationFrame(() => {
      const button = pager && pager.querySelector("button:not([disabled])");
      if (button) button.focus({ preventScroll: true });
    });
  }

  function renderPendingEvents() {
    const pending = state.data.events.filter((event) => event.status === "Pending");
    els.adminPendingList.innerHTML = pending.length
      ? pending.map((event) => `
        <div class="list-item">
          <div>
            <strong>${ui.escapeHtml(event.title)}</strong>
            <small>${ui.escapeHtml(event.organizer)} · ${ui.escapeHtml(ui.formatDate(event.startsAt, { full: true }))} · ${ui.escapeHtml(event.location)}</small>
          </div>
          <div class="list-item-actions">
            <button class="btn btn-lime" type="button" data-action="moderate" data-id="${event.id}" data-status="Published" aria-label="Опубликовать событие «${ui.escapeHtml(event.title)}»">Опубликовать</button>
            <button class="btn btn-danger" type="button" data-action="moderate" data-id="${event.id}" data-status="Rejected" aria-label="Отклонить событие «${ui.escapeHtml(event.title)}»">Отклонить</button>
          </div>
        </div>
      `).join("")
      : `<p class="field-hint">На модерации пусто. Все события уже разобраны.</p>`;
  }

  function renderDepartmentForm() {
    if (!isAdmin() || !state.adminDepartment) return;
    els.departmentName.value = state.adminDepartment.name;
    els.departmentUniversity.value = state.adminDepartment.university;
    els.departmentInvite.value = state.adminDepartment.inviteCode;
    els.departmentInvite.placeholder = "Например, EVENTA2026";
  }

  function renderProfile() {
    const fields = [
      ["Имя", state.user.displayName],
      ["Email", state.user.email],
      ["Группа", state.user.groupName || "нет"],
      ["Курс", state.user.course ? `${state.user.course} курс` : "нет"],
      ["Роль", roleLabel()],
      ["Telegram", state.user.telegramUsername ? `@${state.user.telegramUsername.replace(/^@/, "")}` : "не привязан"]
    ];

    els.profileGrid.innerHTML = fields.map(([label, value]) => `
      <div class="profile-field"><small>${ui.escapeHtml(label)}</small><strong>${ui.escapeHtml(value)}</strong></div>
    `).join("");

    els.telegramStatus.textContent = state.user.telegramLinked ? "Привязан" : "Не привязан";
    els.telegramStatus.className = `tag ${state.user.telegramLinked ? "tag-lime" : ""}`;
    els.unlinkTelegramBtn.classList.toggle("hidden", !state.user.telegramLinked);
  }

  function renderAll() {
    renderHeader();
    renderOverview();
    renderCreateCategories();
    renderMyEvents();
    renderMyTeams();
    renderOrganizerEvents();
    renderAdminUsers();
    renderPendingEvents();
    renderDepartmentForm();
    renderProfile();
  }

  async function loadAll() {
    state.data = await api.get("/api/bootstrap");
    state.user = state.data.currentUser;
    if (!state.user) {
      window.location.href = ui.loginUrl(`/cabinet.html${window.location.hash || ""}`);
      return;
    }

    state.myEvents = await api.get("/api/me/events");
    state.myTeams = (state.data.teamRequests || []).filter((request) => request.isMine);

    if (isOrganizer()) {
      await loadOrganizerPage(1, false);
    } else {
      state.organizerEvents = [];
      state.organizerPage = { page: 1, pageSize: 20, total: 0 };
    }

    if (isAdmin()) {
      await loadAdminUsersPage(1, false);
    } else {
      state.adminUsers = [];
      state.adminUsersPage = { page: 1, pageSize: 20, total: 0 };
    }

    state.adminDepartment = isAdmin() ? await api.get("/api/admin/department") : null;
    renderAll();
    initTelegramLink();
  }

  async function loadOrganizerPage(page, moveFocus) {
    if (!isOrganizer()) return;
    const meta = normalizePage(
      await api.get(`/api/organizer/events?page=${page}&pageSize=${state.organizerPage.pageSize}`),
      state.organizerPage.pageSize
    );
    state.organizerPage = meta;
    state.organizerEvents = meta.items;
    if (!state.organizerEvents.some((event) => event.id === state.selectedEventId)) {
      state.selectedEventId = state.organizerEvents[0] ? state.organizerEvents[0].id : null;
    }
    renderOrganizerEvents();
    renderPager(els.organizerEventsPager, meta);
    if (state.selectedEventId) {
      await loadParticipants(state.selectedEventId);
    } else {
      state.participants = [];
      renderParticipants();
    }
    if (moveFocus) focusPager(els.organizerEventsPager);
  }

  async function loadAdminUsersPage(page, moveFocus) {
    if (!isAdmin()) return;
    const meta = normalizePage(
      await api.get(`/api/admin/users?page=${page}&pageSize=${state.adminUsersPage.pageSize}`),
      state.adminUsersPage.pageSize
    );
    state.adminUsersPage = meta;
    state.adminUsers = meta.items;
    renderAdminUsers();
    renderPager(els.adminUsersPager, meta);
    if (moveFocus) focusPager(els.adminUsersPager);
  }

  async function loadParticipants(eventId) {
    if (!eventId) {
      state.participants = [];
      renderParticipants();
      return;
    }
    state.selectedEventId = Number(eventId);
    state.participants = await api.get(`/api/events/${eventId}/participants`);
    renderParticipants();
  }

  function setFieldError(field, message) {
    if (!field) return;
    const wrapper = field.closest(".field");
    if (!wrapper) return;
    const errorId = `${field.id}-error`;
    let error = document.getElementById(errorId);
    if (!error) {
      error = document.createElement("span");
      error.id = errorId;
      error.className = "field-error";
      wrapper.appendChild(error);
    }
    field.setAttribute("aria-invalid", "true");
    field.setAttribute("aria-describedby", errorId);
    error.textContent = message;
  }

  function clearFieldError(field) {
    if (!field || !field.id) return;
    const error = document.getElementById(`${field.id}-error`);
    if (error) error.remove();
    field.removeAttribute("aria-invalid");
    if (field.getAttribute("aria-describedby") === `${field.id}-error`) {
      field.removeAttribute("aria-describedby");
    }
  }

  function setCreateMin() {
    const input = document.getElementById("createStartsAt");
    if (!input) return;
    const now = new Date();
    now.setMinutes(now.getMinutes() - now.getTimezoneOffset());
    input.min = now.toISOString().slice(0, 16);
  }

  function validateCreateForm() {
    const fields = {
      title: document.getElementById("createTitle"),
      category: els.createCategory,
      startsAt: document.getElementById("createStartsAt"),
      capacity: document.getElementById("createCapacity"),
      location: document.getElementById("createLocation")
    };
    Object.values(fields).forEach(clearFieldError);

    const firstInvalid = [];
    if (fields.title.value.trim().length < 3) {
      setFieldError(fields.title, "Название должно быть не короче 3 символов.");
      firstInvalid.push(fields.title);
    }
    if (!fields.category.value) {
      setFieldError(fields.category, "Выбери категорию события.");
      firstInvalid.push(fields.category);
    }
    if (!fields.startsAt.value) {
      setFieldError(fields.startsAt, "Укажи дату и время.");
      firstInvalid.push(fields.startsAt);
    } else if (new Date(fields.startsAt.value).getTime() <= Date.now()) {
      setFieldError(fields.startsAt, "Дата события уже прошла.");
      firstInvalid.push(fields.startsAt);
    }
    if (fields.location.value.trim().length < 2) {
      setFieldError(fields.location, "Укажи место проведения.");
      firstInvalid.push(fields.location);
    }
    if (fields.capacity.value) {
      const capacity = Number(fields.capacity.value);
      if (!Number.isInteger(capacity) || capacity <= 0 || capacity > 5000) {
        setFieldError(fields.capacity, "Количество мест должно быть от 1 до 5000.");
        firstInvalid.push(fields.capacity);
      }
    }

    if (firstInvalid.length) {
      firstInvalid[0].focus();
      return false;
    }
    return true;
  }

  function mapCreateServerError(message) {
    const fieldMap = [
      ["назван", "createTitle"],
      ["категор", "createCategory"],
      ["дат", "createStartsAt"],
      ["место", "createLocation"],
      ["количеств", "createCapacity"]
    ];
    const match = fieldMap.find(([needle]) => message.toLowerCase().includes(needle));
    if (match) {
      const field = document.getElementById(match[1]);
      setFieldError(field, message);
      field.focus();
      return;
    }
    ui.toast(message, true);
  }

  async function submitCreateEvent(event) {
    event.preventDefault();
    if (!validateCreateForm()) return;

    const startsAt = document.getElementById("createStartsAt").value;
    const button = els.createForm.querySelector("button[type=submit]");
    const originalLabel = button.textContent;
    button.disabled = true;
    button.textContent = "Отправляем…";
    try {
      await api.post("/api/events", {
        title: document.getElementById("createTitle").value.trim(),
        category: els.createCategory.value,
        startsAt: new Date(startsAt).toISOString(),
        endsAt: null,
        location: document.getElementById("createLocation").value.trim(),
        description: document.getElementById("createDescription").value.trim(),
        organizer: document.getElementById("createOrganizer").value.trim(),
        capacity: document.getElementById("createCapacity").value
          ? Number(document.getElementById("createCapacity").value)
          : null,
        needTeam: document.getElementById("createNeedTeam").checked
      });

      ui.toast(isOrganizer() ? "Событие опубликовано." : "Событие отправлено на модерацию.");
      els.createForm.reset();
      setCreateMin();
      await loadAll();
      showSection(isOrganizer() ? "organizer" : "my-events");
    } catch (error) {
      mapCreateServerError(error.message);
    } finally {
      button.disabled = false;
      button.textContent = originalLabel;
    }
  }

  async function handleListAction(event) {
    const button = event.target.closest("[data-action]");
    if (!button) return;
    const id = Number(button.dataset.id);
    const action = button.dataset.action;

    try {
      if (action === "cancel-going") {
        await api.post(`/api/events/${id}/going`);
        ui.toast("Участие отменено.");
        await loadAll();
      }

      if (action === "team-found" || action === "team-active") {
        await api.patch(`/api/team-requests/${id}/status`, {
          status: action === "team-found" ? "Found" : "Active"
        });
        ui.toast(action === "team-found" ? "Отметили: тима собрана." : "Анкета снова в поиске.");
        await loadAll();
      }

      if (action === "team-delete") {
        const request = state.myTeams.find((item) => item.id === id);
        const label = request ? request.roleTag : "без названия";
        if (!window.confirm(`Удалить анкету «${label}»? Она исчезнет со стены напарников.`)) return;
        await api.delete(`/api/team-requests/${id}`);
        ui.toast("Анкета удалена.");
        await loadAll();
      }

      if (action === "participants") {
        state.selectedEventId = id;
        els.organizerEventSelect.value = String(id);
        await loadParticipants(id);
        showSection("organizer");
      }

      if (action === "event-delete") {
        const event = state.organizerEvents.find((item) => item.id === id);
        const label = event ? event.title : "без названия";
        if (!window.confirm(`Удалить событие «${label}»? Это действие нельзя отменить.`)) return;
        await api.delete(`/api/events/${id}`);
        ui.toast("Событие удалено.");
        await loadAll();
      }

      if (action === "checkin") {
        await api.post(`/api/events/${state.selectedEventId}/checkin`, {
          userId: button.dataset.userId,
          checkedIn: button.dataset.checked === "true"
        });
        await loadParticipants(state.selectedEventId);
      }

      if (action === "moderate") {
        if (button.dataset.status === "Rejected") {
          const event = (state.data.events || []).find((item) => item.id === id);
          const label = event ? event.title : "без названия";
          if (!window.confirm(`Отклонить событие «${label}»? Организатор увидит отказ.`)) return;
        }
        await api.patch(`/api/admin/events/${id}/moderate`, { status: button.dataset.status });
        ui.toast(button.dataset.status === "Published" ? "Событие опубликовано." : "Событие отклонено.");
        await loadAll();
      }

      if (action === "user-status") {
        const userId = button.dataset.id;
        const user = state.adminUsers.find((item) => String(item.id) === String(userId));
        const label = user ? user.displayName : "без имени";
        const blocking = button.dataset.status === "Blocked";
        if (!window.confirm(blocking
          ? `Заблокировать пользователя «${label}»? Он не сможет войти и записываться на события.`
          : `Разблокировать пользователя «${label}»? Он снова сможет войти.`)) return;
        await api.patch(`/api/admin/users/${encodeURIComponent(userId)}/status`, { status: button.dataset.status });
        ui.toast("Статус пользователя обновлён.");
        await loadAll();
      }
    } catch (error) {
      ui.toast(error.message, true);
    }
  }

  async function handleRoleChange(event) {
    const select = event.target.closest("[data-role-select]");
    if (!select || select.disabled) return;
    const target = state.adminUsers.find((user) => String(user.id) === select.dataset.roleSelect);
    const previousRole = select.dataset.previousRole || "Student";
    if (select.value === previousRole) return;
    if (target && String(target.id) === String(state.user.id)) {
      select.value = previousRole;
      ui.toast("Свою роль менять нельзя.", true);
      return;
    }
    const label = target ? target.displayName : "пользователя";
    if (!window.confirm(`Сменить роль пользователя «${label}» на «${roleLabelFor(select.value)}»?`)) {
      select.value = previousRole;
      return;
    }
    try {
      await api.patch(`/api/admin/users/${select.dataset.roleSelect}/role`, { role: select.value });
      select.dataset.previousRole = select.value;
      ui.toast("Роль обновлена.");
      await loadAll();
    } catch (error) {
      select.value = previousRole;
      ui.toast(error.message, true);
    }
  }

  async function submitDepartment(event) {
    event.preventDefault();
    const payload = {
      name: els.departmentName.value.trim(),
      university: els.departmentUniversity.value.trim(),
      inviteCode: els.departmentInvite.value.trim()
    };

    try {
      await api.patch("/api/admin/department", payload);
      ui.toast("Настройки кафедры сохранены.");
      await loadAll();
    } catch (error) {
      ui.toast(error.message, true);
    }
  }

  function telegramPayload(user) {
    return {
      id: Number(user.id),
      firstName: user.first_name || "",
      lastName: user.last_name || "",
      username: user.username || "",
      photoUrl: user.photo_url || "",
      authDate: Number(user.auth_date),
      hash: user.hash
    };
  }

  window.onTelegramLink = async function (user) {
    try {
      await api.post("/api/auth/link-telegram", telegramPayload(user));
      ui.toast("Telegram привязан.");
      await loadAll();
    } catch (error) {
      ui.toast(error.message, true);
    }
  };

  async function initTelegramLink() {
    if (!els.telegramLinkSlot) return;
    if (state.user.telegramLinked) {
      delete els.telegramLinkSlot.dataset.mounted;
      els.telegramLinkSlot.innerHTML = `<span class="telegram-hint">Telegram уже привязан. Напарники смогут написать тебе в один клик.</span>`;
      return;
    }

    if (els.telegramLinkSlot.dataset.mounted === "1") {
      return;
    }

    try {
      const config = await api.get("/api/config");
      if (!config.telegramBotUsername) {
        delete els.telegramLinkSlot.dataset.mounted;
        els.telegramLinkSlot.innerHTML = `<span class="telegram-hint">Telegram-вход включится после настройки бота кафедры.</span>`;
        return;
      }

      els.telegramLinkSlot.dataset.mounted = "1";
      els.telegramLinkSlot.innerHTML = "";
      const script = document.createElement("script");
      script.async = true;
      script.src = "https://telegram.org/js/telegram-widget.js?22";
      script.setAttribute("data-telegram-login", config.telegramBotUsername);
      script.setAttribute("data-size", "large");
      script.setAttribute("data-radius", "8");
      script.setAttribute("data-onauth", "onTelegramLink(user)");
      script.setAttribute("data-request-access", "write");
      els.telegramLinkSlot.appendChild(script);
    } catch (error) {
      els.telegramLinkSlot.innerHTML = `<span class="telegram-hint">Telegram временно недоступен.</span>`;
    }
  }

  async function unlinkTelegram() {
    try {
      await api.post("/api/auth/unlink-telegram");
      ui.toast("Telegram отвязан.");
      await loadAll();
    } catch (error) {
      ui.toast(error.message, true);
    }
  }

  async function logout() {
    try {
      await api.logout();
    } catch (error) {
      // logout should still leave the page even if the session already expired
    }
    window.location.href = "/";
  }

  function bindEvents() {
    els.nav.addEventListener("click", (event) => {
      const button = event.target.closest("[data-section]");
      if (button) showSection(button.dataset.section);
    });

    document.querySelectorAll("[data-goto]").forEach((button) => {
      button.addEventListener("click", () => showSection(button.dataset.goto));
    });

    els.createForm.addEventListener("submit", submitCreateEvent);
    els.createForm.addEventListener("input", (event) => clearFieldError(event.target));
    els.createForm.addEventListener("change", (event) => clearFieldError(event.target));
    els.organizerEventSelect.addEventListener("change", () => {
      loadParticipants(els.organizerEventSelect.value).catch((error) => ui.toast(error.message, true));
    });

    els.organizerEventsPager.addEventListener("click", (event) => {
      const button = event.target.closest("[data-page]");
      if (!button) return;
      const page = state.organizerPage.page + (button.dataset.page === "next" ? 1 : -1);
      loadOrganizerPage(page, true).catch((error) => ui.toast(error.message, true));
    });

    els.adminUsersPager.addEventListener("click", (event) => {
      const button = event.target.closest("[data-page]");
      if (!button) return;
      const page = state.adminUsersPage.page + (button.dataset.page === "next" ? 1 : -1);
      loadAdminUsersPage(page, true).catch((error) => ui.toast(error.message, true));
    });

    els.myEventsList.addEventListener("click", handleListAction);
    els.myTeamsList.addEventListener("click", handleListAction);
    els.organizerEventsList.addEventListener("click", handleListAction);
    els.organizerParticipantsList.addEventListener("click", handleListAction);
    els.adminPendingList.addEventListener("click", handleListAction);
    els.adminUsersBody.addEventListener("click", handleListAction);
    els.adminUsersBody.addEventListener("change", handleRoleChange);
    els.departmentForm.addEventListener("submit", submitDepartment);
    els.unlinkTelegramBtn.addEventListener("click", unlinkTelegram);
    els.logoutBtn.addEventListener("click", logout);
    els.logoutBtnBottom.addEventListener("click", logout);

    window.addEventListener("popstate", () => {
      showSection(window.location.hash.replace("#", "") || "overview", { history: false });
    });
  }

  async function init() {
    bindEvents();
    try {
      await loadAll();
      showSection(window.location.hash.replace("#", "") || "overview", { history: false });
    } catch (error) {
      if (error.status === 401) {
        window.location.href = ui.loginUrl(`/cabinet.html${window.location.hash || ""}`);
        return;
      }
      ui.toast(error.message, true);
    }
  }

  document.addEventListener("DOMContentLoaded", init);
})();
