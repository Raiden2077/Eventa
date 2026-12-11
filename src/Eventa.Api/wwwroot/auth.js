(function () {
  const api = window.EventaApi;
  const ui = window.EventaUI;
  const params = new URLSearchParams(window.location.search);
  const requestedReturn = params.get("returnUrl") || "/cabinet.html";
  const returnUrl = requestedReturn.startsWith("/") && !requestedReturn.startsWith("//")
    ? requestedReturn
    : "/cabinet.html";

  const els = {
    loginTab: document.getElementById("loginTab"),
    registerTab: document.getElementById("registerTab"),
    loginForm: document.getElementById("loginForm"),
    registerForm: document.getElementById("registerForm"),
    telegramCompleteForm: document.getElementById("telegramCompleteForm"),
    error: document.getElementById("authError"),
    success: document.getElementById("authSuccess"),
    telegramSlot: document.getElementById("telegramSlot"),
    telegramSlotRegister: document.getElementById("telegramSlotRegister"),
    telegramName: document.getElementById("telegramName"),
    telegramGroup: document.getElementById("telegramGroup"),
    telegramCourse: document.getElementById("telegramCourse"),
    telegramInvite: document.getElementById("telegramInvite")
  };

  let pendingTelegram = null;

  function showError(message) {
    els.error.textContent = message;
    els.error.classList.remove("hidden");
    els.success.classList.add("hidden");
  }

  function showSuccess(message) {
    els.success.textContent = message;
    els.success.classList.remove("hidden");
    els.error.classList.add("hidden");
  }

  function hideMessages() {
    els.error.classList.add("hidden");
    els.success.classList.add("hidden");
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

  function clearFormErrors(form) {
    form.querySelectorAll(".field-error").forEach((error) => error.remove());
    form.querySelectorAll('[aria-invalid="true"]').forEach((field) => {
      field.removeAttribute("aria-invalid");
      if (field.getAttribute("aria-describedby") === `${field.id}-error`) {
        field.removeAttribute("aria-describedby");
      }
    });
  }

  function validateRules(rules) {
    let firstInvalid = null;
    [...new Set(rules.map(([field]) => field))].forEach(clearFieldError);
    rules.forEach(([field, valid, message]) => {
      if (!valid) {
        setFieldError(field, message);
        if (!firstInvalid) firstInvalid = field;
      }
    });
    if (firstInvalid) {
      firstInvalid.focus();
      return false;
    }
    return true;
  }

  function emailValid(value) {
    return /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(value);
  }

  function mapServerError(form, message, prefix) {
    const lower = message.toLowerCase();
    if (lower.includes("неверный email") || lower.includes("неверный пароль")) {
      showError(message);
      return;
    }
    const candidates = [
      [/парол/, `${prefix}Password`],
      [/email|почт/, `${prefix}Email`],
      [/имя|имени/, `${prefix}Name`],
      [/групп/, `${prefix}Group`],
      [/курс/, `${prefix}Course`],
      [/инвайт|код/, `${prefix}Invite`]
    ];
    const match = candidates.find(([pattern]) => pattern.test(lower));
    const field = match ? document.getElementById(match[1]) : null;
    if (field && form.contains(field)) {
      setFieldError(field, message);
      field.focus();
      return;
    }
    showError(message);
  }

  function setMode(mode) {
    const isRegister = mode === "register";
    els.loginTab.classList.toggle("is-active", !isRegister);
    els.registerTab.classList.toggle("is-active", isRegister);
    els.loginTab.setAttribute("aria-pressed", String(!isRegister));
    els.registerTab.setAttribute("aria-pressed", String(isRegister));
    els.loginForm.classList.toggle("hidden", isRegister);
    els.registerForm.classList.toggle("hidden", !isRegister);
    els.telegramCompleteForm.classList.add("hidden");
    clearFormErrors(els.loginForm);
    clearFormErrors(els.registerForm);
    clearFormErrors(els.telegramCompleteForm);
    hideMessages();
  }

  function setLoading(button, loading) {
    if (!button) return;
    button.disabled = loading;
    if (!button.dataset.label) button.dataset.label = button.textContent;
    button.textContent = loading ? "Отправляем…" : button.dataset.label;
  }

  async function redirectAfterAuth() {
    window.location.href = returnUrl;
  }

  async function onLogin(event) {
    event.preventDefault();
    hideMessages();
    const email = document.getElementById("loginEmail");
    const password = document.getElementById("loginPassword");
    const valid = validateRules([
      [email, emailValid(email.value.trim()), "Похоже, в email опечатка."],
      [email, Boolean(email.value.trim()), "Введи email."],
      [password, password.value.length >= 8, "Пароль должен быть не короче 8 символов."],
      [password, Boolean(password.value), "Введи пароль."]
    ]);
    if (!valid) return;

    const button = els.loginForm.querySelector("button[type=submit]");
    setLoading(button, true);
    try {
      await api.post("/api/auth/login", {
        email: email.value.trim(),
        password: password.value,
        rememberMe: document.getElementById("loginRemember").checked
      });
      await redirectAfterAuth();
    } catch (error) {
      mapServerError(els.loginForm, error.message, "login");
      setLoading(button, false);
    }
  }

  async function onRegister(event) {
    event.preventDefault();
    hideMessages();
    const name = document.getElementById("registerName");
    const group = document.getElementById("registerGroup");
    const course = document.getElementById("registerCourse");
    const invite = document.getElementById("registerInvite");
    const email = document.getElementById("registerEmail");
    const password = document.getElementById("registerPassword");
    const valid = validateRules([
      [name, name.value.trim().length >= 2, "Введи имя — хотя бы 2 символа."],
      [group, Boolean(group.value.trim()), "Введи группу."],
      [course, Boolean(course.value), "Выбери курс."],
      [invite, Boolean(invite.value.trim()), "Введи инвайт-код."],
      [email, emailValid(email.value.trim()), "Похоже, в email опечатка."],
      [email, Boolean(email.value.trim()), "Введи email."],
      [password, password.value.length >= 8, "Пароль должен быть не короче 8 символов."],
      [password, Boolean(password.value), "Придумай пароль."]
    ]);
    if (!valid) return;

    const button = els.registerForm.querySelector("button[type=submit]");
    setLoading(button, true);
    try {
      await api.post("/api/auth/register", {
        email: email.value.trim(),
        password: password.value,
        displayName: name.value.trim(),
        groupName: group.value.trim(),
        course: Number(course.value),
        inviteCode: invite.value.trim()
      });
      await redirectAfterAuth();
    } catch (error) {
      mapServerError(els.registerForm, error.message, "register");
      setLoading(button, false);
    }
  }

  async function submitTelegramAuth(payload) {
    try {
      await api.post("/api/auth/telegram", payload);
      await redirectAfterAuth();
    } catch (error) {
      if (error.code === "invite_required") {
        pendingTelegram = payload;
        els.loginForm.classList.add("hidden");
        els.registerForm.classList.add("hidden");
        els.telegramCompleteForm.classList.remove("hidden");
        els.telegramName.value = [payload.firstName, payload.lastName].filter(Boolean).join(" ");
        showSuccess("Telegram подтверждён. Осталось заполнить профиль.");
        els.telegramInvite.focus();
        return;
      }
      showError(error.message);
    }
  }

  async function onTelegramComplete(event) {
    event.preventDefault();
    if (!pendingTelegram) {
      showError("Сессия Telegram истекла. Попробуй войти заново.");
      setMode("login");
      return;
    }

    hideMessages();
    const valid = validateRules([
      [els.telegramName, els.telegramName.value.trim().length >= 2, "Введи имя — хотя бы 2 символа."],
      [els.telegramGroup, Boolean(els.telegramGroup.value.trim()), "Введи группу."],
      [els.telegramCourse, Boolean(els.telegramCourse.value), "Выбери курс."],
      [els.telegramInvite, Boolean(els.telegramInvite.value.trim()), "Введи инвайт-код."]
    ]);
    if (!valid) return;

    const button = els.telegramCompleteForm.querySelector("button[type=submit]");
    setLoading(button, true);
    try {
      await api.post("/api/auth/telegram", Object.assign({}, pendingTelegram, {
        inviteCode: els.telegramInvite.value.trim(),
        displayName: els.telegramName.value.trim(),
        groupName: els.telegramGroup.value.trim(),
        course: Number(els.telegramCourse.value)
      }));
      await redirectAfterAuth();
    } catch (error) {
      mapServerError(els.telegramCompleteForm, error.message, "telegram");
      setLoading(button, false);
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

  window.onTelegramAuth = function (user) {
    const payload = telegramPayload(user);
    submitTelegramAuth(payload);
  };

  function mountTelegramWidget(slot, botUsername) {
    if (!slot) return;
    slot.innerHTML = "";
    const script = document.createElement("script");
    script.async = true;
    script.src = "https://telegram.org/js/telegram-widget.js?22";
    script.setAttribute("data-telegram-login", botUsername);
    script.setAttribute("data-size", "large");
    script.setAttribute("data-radius", "8");
    script.setAttribute("data-onauth", "onTelegramAuth(user)");
    script.setAttribute("data-request-access", "write");
    slot.appendChild(script);
  }

  async function initTelegram() {
    try {
      const config = await api.get("/api/config");
      if (!config.telegramBotUsername) {
        const hint = "Telegram-вход включится после настройки бота кафедры. Пока используй email и пароль.";
        if (els.telegramSlot) els.telegramSlot.innerHTML = `<span class="telegram-hint">${hint}</span>`;
        if (els.telegramSlotRegister) els.telegramSlotRegister.innerHTML = `<span class="telegram-hint">${hint}</span>`;
        return;
      }

      mountTelegramWidget(els.telegramSlot, config.telegramBotUsername);
      mountTelegramWidget(els.telegramSlotRegister, config.telegramBotUsername);
    } catch (error) {
      if (els.telegramSlot) els.telegramSlot.innerHTML = `<span class="telegram-hint">Telegram временно недоступен.</span>`;
      if (els.telegramSlotRegister) els.telegramSlotRegister.innerHTML = `<span class="telegram-hint">Telegram временно недоступен.</span>`;
    }
  }

  function init() {
    els.loginTab.addEventListener("click", () => setMode("login"));
    els.registerTab.addEventListener("click", () => setMode("register"));
    els.loginForm.addEventListener("submit", onLogin);
    els.registerForm.addEventListener("submit", onRegister);
    els.telegramCompleteForm.addEventListener("submit", onTelegramComplete);

    [els.loginForm, els.registerForm, els.telegramCompleteForm].forEach((form) => {
      form.addEventListener("input", (event) => {
        clearFieldError(event.target);
        hideMessages();
      });
      form.addEventListener("change", (event) => {
        clearFieldError(event.target);
        hideMessages();
      });
    });

    if (params.get("mode") === "register") {
      setMode("register");
    }

    initTelegram();

    api.currentUser().then((user) => {
      if (user) {
        window.location.href = returnUrl;
      }
    }).catch(() => {});
  }

  document.addEventListener("DOMContentLoaded", init);
})();
