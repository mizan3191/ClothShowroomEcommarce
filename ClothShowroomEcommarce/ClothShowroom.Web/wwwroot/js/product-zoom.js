/* Product detail image magnifier — hover shows a round glass lens that zooms
   the exact area under the cursor. Uses event delegation so it keeps working
   across Blazor interactive navigation and re-renders. Click-to-enlarge is
   handled by the Blazor component (lightbox). */
(function () {
    'use strict';

    var ZOOM = 2.6;          // magnification inside the lens
    var LENS_SIZE = 180;     // diameter in px (matches CSS)
    var bound = false;

    function mediaFrom(target) {
        return target && target.closest ? target.closest('.detail-media.is-zoomable') : null;
    }

    function hideLens(media) {
        if (media) media.classList.remove('is-zooming');
    }

    function ensureLens(media) {
        var lens = media.querySelector('.zoom-lens');
        if (!lens) {
            lens = document.createElement('div');
            lens.className = 'zoom-lens';
            lens.setAttribute('aria-hidden', 'true');
            media.appendChild(lens);
        }
        return lens;
    }

    function updateLens(e) {
        var media = mediaFrom(e.target);
        if (!media) return;

        // Never show the lens while the full-screen lightbox is open.
        if (document.querySelector('.pd-lightbox')) {
            hideLens(media);
            return;
        }

        var img = media.querySelector('img');
        if (!img || !img.complete || img.naturalWidth === 0) return;

        var rect = img.getBoundingClientRect();
        if (rect.width <= 0 || rect.height <= 0) return;

        var x = e.clientX - rect.left;
        var y = e.clientY - rect.top;
        if (x < 0 || y < 0 || x > rect.width || y > rect.height) {
            hideLens(media);
            return;
        }

        var lens = ensureLens(media);
        var size = lens.offsetWidth || LENS_SIZE;
        var r = size / 2;

        // Keep the round lens fully inside the image bounds.
        var cx = Math.min(Math.max(x, r), rect.width - r);
        var cy = Math.min(Math.max(y, r), rect.height - r);

        var mediaRect = media.getBoundingClientRect();
        var left = (rect.left - mediaRect.left) + cx - r;
        var top = (rect.top - mediaRect.top) + cy - r;

        // Background is scaled around the exact cursor point.
        var bgX = -(x * ZOOM - r);
        var bgY = -(y * ZOOM - r);

        lens.style.transform = 'translate(' + left + 'px,' + top + 'px)';
        lens.style.backgroundImage = 'url("' + (img.currentSrc || img.src) + '")';
        lens.style.backgroundSize = (rect.width * ZOOM) + 'px ' + (rect.height * ZOOM) + 'px';
        lens.style.backgroundPosition = bgX + 'px ' + bgY + 'px';

        media.classList.add('is-zooming');
    }

    function onMouseOut(e) {
        var media = mediaFrom(e.target);
        if (!media) return;
        // Ignore transitions between children of the same media box.
        var to = e.relatedTarget;
        if (to && media.contains(to)) return;
        hideLens(media);
    }

    function onScroll() {
        var active = document.querySelectorAll('.detail-media.is-zooming');
        for (var i = 0; i < active.length; i++) hideLens(active[i]);
    }

    function onKeyDown(e) {
        if (e.key !== 'Escape') return;
        var close = document.querySelector('.pd-lightbox-close');
        if (close) close.click();
    }

    function bind() {
        if (bound) return;
        bound = true;
        document.addEventListener('mousemove', updateLens, { passive: true });
        document.addEventListener('mouseout', onMouseOut, { passive: true });
        document.addEventListener('click', function (e) {
            var media = mediaFrom(e.target);
            if (media) hideLens(media);
        }, true);
        window.addEventListener('scroll', onScroll, { passive: true, capture: true });
        document.addEventListener('keydown', onKeyDown);
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', bind);
    } else {
        bind();
    }
})();
