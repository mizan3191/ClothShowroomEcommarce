window.clothiqueVisitor = {
    key() {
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

    savedLocation() {
        try {
            const raw = localStorage.getItem('clothique.location');
            if (!raw) return null;
            const loc = JSON.parse(raw);
            if (!loc || typeof loc.latitude !== 'number' || typeof loc.longitude !== 'number') return null;
            if (!loc.at || Date.now() - loc.at > 30 * 24 * 60 * 60 * 1000) return null;
            return { latitude: loc.latitude, longitude: loc.longitude, accuracy: loc.accuracy || 0 };
        } catch {
            return null;
        }
    },

    currentLocation() {
        return new Promise((resolve, reject) => {
            if (!navigator.geolocation) {
                reject('Geolocation is not supported by this browser.');
                return;
            }
            navigator.geolocation.getCurrentPosition(
                p => {
                    const loc = {
                        latitude: p.coords.latitude,
                        longitude: p.coords.longitude,
                        accuracy: p.coords.accuracy || 0
                    };
                    try {
                        localStorage.setItem('clothique.location', JSON.stringify({
                            latitude: loc.latitude,
                            longitude: loc.longitude,
                            accuracy: loc.accuracy,
                            at: Date.now()
                        }));
                    } catch { /* storage full or blocked */ }
                    resolve(loc);
                },
                err => reject(err && err.message ? err.message : 'Location permission denied.'),
                { enableHighAccuracy: true, timeout: 12000, maximumAge: 600000 }
            );
        });
    }
};
