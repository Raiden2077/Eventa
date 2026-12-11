(function () {
  let csrfToken = null;

  class ApiError extends Error {
    constructor(message, status, code) {
      super(message);
      this.name = "ApiError";
      this.status = status;
      this.code = code;
    }
  }

  function networkError(error) {
    if (error instanceof TypeError) {
      return new ApiError("Не удалось связаться с сервером. Проверь соединение и попробуй ещё раз.");
    }
    return error;
  }

  async function fetchOrNetworkError(path, options) {
    try {
      return await fetch(path, options);
    } catch (error) {
      throw networkError(error);
    }
  }

  async function getCsrf(force) {
    if (!csrfToken || force) {
      const response = await fetchOrNetworkError("/api/auth/csrf", { credentials: "same-origin" });
      if (!response.ok) {
        throw new ApiError("Не удалось подготовить форму. Обнови страницу.", response.status);
      }
      const data = await response.json();
      csrfToken = data.token;
    }
    return csrfToken;
  }

  async function request(path, options) {
    const opts = Object.assign({ credentials: "same-origin" }, options || {});
    const method = (opts.method || "GET").toUpperCase();
    const headers = new Headers(opts.headers || {});

    if (opts.body && !(opts.body instanceof FormData) && !headers.has("Content-Type")) {
      headers.set("Content-Type", "application/json");
    }

    if (!["GET", "HEAD", "OPTIONS"].includes(method)) {
      headers.set("X-CSRF-TOKEN", await getCsrf());
    }

    opts.headers = headers;

    const response = await fetchOrNetworkError(path, opts);
    const contentType = response.headers.get("content-type") || "";
    let data = null;

    if (response.status !== 204) {
      if (contentType.includes("application/json")) {
        data = await response.json();
      } else {
        data = await response.text();
      }
    }

    if (!response.ok) {
      const message = data && typeof data === "object" && data.error
        ? data.error
        : "Что-то пошло не так. Попробуй ещё раз.";
      throw new ApiError(message, response.status, data && data.code);
    }

    return data;
  }

  function jsonRequest(method, path, body) {
    return request(path, {
      method,
      body: body === undefined ? undefined : JSON.stringify(body)
    });
  }

  const api = {
    ApiError,
    get: (path) => request(path),
    post: (path, body) => jsonRequest("POST", path, body),
    patch: (path, body) => jsonRequest("PATCH", path, body),
    delete: (path) => request(path, { method: "DELETE" }),
    request,
    getCsrf,
    currentUser: async () => {
      try {
        return await request("/api/auth/me");
      } catch (error) {
        if (error instanceof ApiError && error.status === 401) {
          return null;
        }
        throw error;
      }
    },
    logout: async () => {
      await request("/api/auth/logout", { method: "POST" });
      csrfToken = null;
    }
  };

  function escapeHtml(value) {
    return String(value == null ? "" : value)
      .replaceAll("&", "&amp;")
      .replaceAll("<", "&lt;")
      .replaceAll(">", "&gt;")
      .replaceAll('"', "&quot;")
      .replaceAll("'", "&#039;");
  }

  function formatDate(value) {
    if (!value) return "—";
    const date = new Date(value);
    return new Intl.DateTimeFormat("ru-RU", {
      day: "numeric",
      month: "short",
      hour: "2-digit",
      minute: "2-digit"
    }).format(date);
  }

  function formatDay(value) {
    if (!value) return "—";
    const date = new Date(value);
    const today = new Date();
    const tomorrow = new Date(today);
    tomorrow.setDate(today.getDate() + 1);

    const sameDay = (a, b) =>
      a.getFullYear() === b.getFullYear() &&
      a.getMonth() === b.getMonth() &&
      a.getDate() === b.getDate();

    if (sameDay(date, today)) return "Сегодня";
    if (sameDay(date, tomorrow)) return "Завтра";

    return new Intl.DateTimeFormat("ru-RU", {
      day: "numeric",
      month: "short"
    }).format(date);
  }

  function formatTime(value) {
    if (!value) return "";
    return new Intl.DateTimeFormat("ru-RU", {
      hour: "2-digit",
      minute: "2-digit"
    }).format(new Date(value));
  }

  function initials(name) {
    return String(name || "?")
      .trim()
      .split(/\s+/)
      .slice(0, 2)
      .map((part) => part[0])
      .join("")
      .toUpperCase();
  }

  function toast(message, isError) {
    const element = document.getElementById("toast");
    if (!element) return;
    const error = Boolean(isError);
    element.textContent = message;
    element.classList.toggle("is-error", error);
    element.setAttribute("role", error ? "alert" : "status");
    element.setAttribute("aria-live", error ? "assertive" : "polite");
    element.setAttribute("aria-atomic", "true");
    element.classList.add("is-visible");
    clearTimeout(toast.timer);
    toast.timer = setTimeout(() => {
      element.classList.remove("is-visible");
    }, error ? 5000 : 3200);
  }

  function debounce(fn, wait) {
    let timer = null;
    return function () {
      const args = arguments;
      clearTimeout(timer);
      timer = setTimeout(() => fn.apply(null, args), wait);
    };
  }

  function loginUrl(returnUrl) {
    return "/login.html?returnUrl=" + encodeURIComponent(returnUrl || window.location.pathname);
  }

  window.EventaApi = api;
  window.EventaUI = {
    escapeHtml,
    formatDate,
    formatDay,
    formatTime,
    initials,
    toast,
    debounce,
    loginUrl
  };
})();
