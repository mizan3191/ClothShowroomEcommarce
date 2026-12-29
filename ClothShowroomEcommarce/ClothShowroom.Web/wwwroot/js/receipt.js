// Sizes the 80 mm thermal invoice's print page to the exact invoice height so the
// browser's print dialog never adds a second blank page. The CSS carries a fixed
// fallback @page size; this replaces it with the measured height (in mm at 96 dpi).
window.clothiqueReceiptFit = function () {
    const paper = document.querySelector('.rcpt-paper');
    if (!paper) return;

    const apply = function () {
        const mm = Math.ceil(paper.getBoundingClientRect().height * 25.4 / 96) + 2;
        let style = document.getElementById('rcpt-page-size');
        if (!style) {
            style = document.createElement('style');
            style.id = 'rcpt-page-size';
            document.head.appendChild(style);
        }
        style.textContent = '@page { size: 80mm ' + mm + 'mm; margin: 0; }';
    };

    apply();
    if (document.fonts && document.fonts.ready) {
        document.fonts.ready.then(apply).catch(function () { });
    }
    if (window._rcptFitHandler) {
        window.removeEventListener('resize', window._rcptFitHandler);
    }
    window._rcptFitHandler = apply;
    window.addEventListener('resize', apply);
};
