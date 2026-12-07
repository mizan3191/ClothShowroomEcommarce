window.clothiqueChat = {
    visitorKey() {
        try {
            let key = localStorage.getItem('clothique.chat.visitor');
            if (!key) {
                key = 'v-' + (window.crypto && crypto.randomUUID
                    ? crypto.randomUUID()
                    : Date.now().toString(36) + '-' + Math.random().toString(36).slice(2));
                localStorage.setItem('clothique.chat.visitor', key);
            }
            return key;
        } catch {
            return 'v-temp-' + Date.now().toString(36);
        }
    },
    scrollToBottom(id) {
        const el = document.getElementById(id);
        if (el) el.scrollTop = el.scrollHeight;
    },
    focus(id) {
        const el = document.getElementById(id);
        if (el) el.focus();
    }
};
