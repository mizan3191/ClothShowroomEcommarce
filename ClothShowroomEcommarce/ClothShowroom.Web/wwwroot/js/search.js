// Storefront search helpers: recent searches + client side navigation.
(function () {
    const key = "clothique.recentSearches";
    const limit = 6;

    function read() {
        try {
            const raw = localStorage.getItem(key);
            const list = raw ? JSON.parse(raw) : [];
            return Array.isArray(list) ? list.filter(x => typeof x === "string" && x.trim().length > 0) : [];
        } catch {
            return [];
        }
    }

    function write(list) {
        try {
            localStorage.setItem(key, JSON.stringify(list));
        } catch {
            // Storage can be disabled; search still works without history.
        }
        return list;
    }

    window.clothiqueSearch = {
        getRecent() {
            return read();
        },
        addRecent(term) {
            const clean = (term || "").trim();
            if (!clean) return read();
            const list = read().filter(x => x.toLowerCase() !== clean.toLowerCase());
            list.unshift(clean);
            return write(list.slice(0, limit));
        },
        clearRecent() {
            try {
                localStorage.removeItem(key);
            } catch {
                // ignore
            }
        },
        navigate(url) {
            window.location.href = url;
        }
    };
})();
