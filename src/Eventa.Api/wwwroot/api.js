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
        // 401 здесь ожидаем: на публичной странице и экране входа пользователя может не быть.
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

  const iconPaths = {
    pin: '<path d="M12 21s7-6.1 7-12a7 7 0 1 0-14 0c0 5.9 7 12 7 12Z"></path><circle cx="12" cy="9" r="2.5"></circle>',
    user: '<path d="M20 21a8 8 0 0 0-16 0"></path><circle cx="12" cy="7" r="4"></circle>',
    flame: '<path d="M12 22c4 0 7-2.8 7-6.6 0-3.4-2.2-6.1-4.6-8.4-.5 2.1-1.7 3.3-2.9 3.7.2-2.7-.8-5.1-2.5-6.7.2 3.2-1.4 5-3 6.7C4.7 12.1 5 13.8 5 15.4 5 19.2 8 22 12 22Z"></path>',
    check: '<path d="M4 12.5 9.5 18 20 6.5"></path>',
    calendar: '<rect x="3" y="5" width="18" height="16" rx="2"></rect><path d="M8 3v4M16 3v4M3 10h18"></path>'
  };

  function icon(name, className) {
    const paths = iconPaths[name];
    if (!paths) return "";
    return `<svg class="icon${className ? ` ${className}` : ""}" viewBox="0 0 24 24" aria-hidden="true" focusable="false">${paths}</svg>`;
  }

  function formatDate(value, options) {
    if (!value) return "нет";
    const date = new Date(value);
    if (Number.isNaN(date.getTime())) return "нет";

    if (options && options.full) {
      const pad = (part) => String(part).padStart(2, "0");
      return `${pad(date.getDate())}.${pad(date.getMonth() + 1)}.${date.getFullYear()} ${pad(date.getHours())}:${pad(date.getMinutes())}`;
    }

    const format = {
      day: "numeric",
      month: "short",
      hour: "2-digit",
      minute: "2-digit"
    };
    if (date.getFullYear() !== new Date().getFullYear()) {
      format.year = "numeric";
    }
    return new Intl.DateTimeFormat("ru-RU", format).format(date);
  }

  function formatDay(value) {
    if (!value) return "нет";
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
    const value = String(name ?? "").trim();
    if (!value) return "?";

    const segmenter = typeof Intl !== "undefined" && Intl.Segmenter
      ? new Intl.Segmenter("ru", { granularity: "grapheme" })
      : null;
    const graphemes = (part) => segmenter
      ? Array.from(segmenter.segment(part), (item) => item.segment)
      : Array.from(part);
    const isPunctuation = (part) => /^[\p{P}\p{Z}\s]+$/u.test(part);

    return value
      .split(/\s+/)
      .filter(Boolean)
      .map((part) => graphemes(part).find((symbol) => !isPunctuation(symbol)) || "")
      .filter(Boolean)
      .slice(0, 2)
      .join("")
      .toUpperCase() || "?";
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
    icon,
    formatDate,
    formatDay,
    formatTime,
    initials,
    toast,
    debounce,
    loginUrl
  };
})();
