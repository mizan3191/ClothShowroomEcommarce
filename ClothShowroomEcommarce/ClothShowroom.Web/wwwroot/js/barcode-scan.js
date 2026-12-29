// Barcode scanner + label printing helpers.
// Scanners behave like keyboards: they type the code quickly and press Enter.
// Reading the field in JS and sending the finished code once avoids per-keystroke
// server round-trips (which can drop or reorder characters over Blazor Server).
(function () {
    window.clothiqueBarcode = {
        attach: function (input, dotNetRef) {
            if (!input || input.dataset.scanBound === '1') return;
            input.dataset.scanBound = '1';
            input.addEventListener('keydown', function (e) {
                if (e.key !== 'Enter') return;
                e.preventDefault();
                var code = (input.value || '').trim();
                if (!code) return;
                input.value = '';
                Promise.resolve(dotNetRef.invokeMethodAsync('HandleBarcodeAsync', code))
                    .catch(function () { })
                    .then(function () { try { input.focus(); } catch (_) { } });
            });
        },
        read: function (input) {
            if (!input) return '';
            var value = (input.value || '').trim();
            input.value = '';
            return value;
        },
        focus: function (input) {
            if (input) { try { input.focus(); } catch (_) { } }
        }
    };

    // Defer window.print() so the interop call returns before the print dialog opens;
    // otherwise a long-open dialog can starve the Blazor Server circuit.
    window.clothiquePrint = function () {
        setTimeout(function () { window.print(); }, 80);
    };

    // Phone fields: strip anything that is not a digit and cap the length. The listener
    // sits on the element itself, so Blazor's delegated oninput handler reads the
    // cleaned value afterwards.
    window.clothiquePhone = {
        digitsOnly: function (input, maxLength) {
            if (!input || input.dataset.digitsBound === '1') return;
            input.dataset.digitsBound = '1';
            input.addEventListener('input', function () {
                var clean = (input.value || '').replace(/\D/g, '').slice(0, maxLength);
                if (clean !== input.value) input.value = clean;
            });
        }
    };
})();
