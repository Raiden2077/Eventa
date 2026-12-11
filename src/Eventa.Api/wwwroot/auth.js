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

  function setMode(mode) {
    const isRegister = mode === "register";
    els.loginTab.classList.toggle("is-active", !isRegister);
    els.registerTab.classList.toggle("is-active", isRegister);
    els.loginTab.setAttribute("aria-selected", String(!isRegister));
    els.registerTab.setAttribute("aria-selected", String(isRegister));
    els.loginForm.classList.toggle("hidden", isRegister);
    els.registerForm.classList.toggle("hidden", !isRegister);
    els.telegramCompleteForm.classList.add("hidden");
    hideMessages();
  }

  function setLoading(button, loading) {
    if (!button) return;
    button.disabled = loading;
    if (!button.dataset.label) button.dataset.label = button.textContent;
    button.textContent = loading ? "Подожди..." : button.dataset.label;
  }

  async function redirectAfterAuth() {
    window.location.href = returnUrl;
  }

  async function onLogin(event) {
    event.preventDefault();
    hideMessages();
    const button = els.loginForm.querySelector("button[type=submit]");
    setLoading(button, true);
    try {
      await api.post("/api/auth/login", {
        email: document.getElementById("loginEmail").value.trim(),
        password: document.getElementById("loginPassword").value,
        rememberMe: document.getElementById("loginRemember").checked
      });
      await redirectAfterAuth();
    } catch (error) {
      showError(error.message);
      setLoading(button, false);
    }
  }

  async function onRegister(event) {
    event.preventDefault();
    hideMessages();
    const button = els.registerForm.querySelector("button[type=submit]");
    setLoading(button, true);
    try {
      await api.post("/api/auth/register", {
        email: document.getElementById("registerEmail").value.trim(),
        password: document.getElementById("registerPassword").value,
        displayName: document.getElementById("registerName").value.trim(),
        groupName: document.getElementById("registerGroup").value.trim(),
        course: Number(document.getElementById("registerCourse").value),
        inviteCode: document.getElementById("registerInvite").value.trim()
      });
      await redirectAfterAuth();
    } catch (error) {
      showError(error.message);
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
      showError(error.message);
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
