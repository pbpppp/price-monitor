(function () {
    'use strict';

    function pollLiveRegion(region) {
        window.setTimeout(function () {
            if (!document.body.contains(region)) {
                return;
            }

            fetch(window.location.href, {
                headers: { 'X-Requested-With': 'fetch' },
                cache: 'no-store'
            }).then(function (response) {
                if (!response.ok) {
                    throw new Error('HTTP ' + response.status);
                }
                return response.text();
            }).then(function (html) {
                var doc = new DOMParser().parseFromString(html, 'text/html');
                var fresh = doc.querySelector('[data-live-region]');
                if (!fresh) {
                    return;
                }

                if (fresh.getAttribute('data-signature') !== region.getAttribute('data-signature')) {
                    region.innerHTML = fresh.innerHTML;
                    region.setAttribute('data-signature', fresh.getAttribute('data-signature') || '');
                    region.setAttribute('data-live-active', fresh.getAttribute('data-live-active') || 'false');
                } else if (fresh.getAttribute('data-live-active') === 'false') {
                    region.setAttribute('data-live-active', 'false');
                }

                if (region.getAttribute('data-live-active') === 'true') {
                    pollLiveRegion(region);
                }
            }).catch(function () {
                if (region.getAttribute('data-live-active') === 'true') {
                    pollLiveRegion(region);
                }
            });
        }, 1500);
    }

    function initLiveRegions() {
        var regions = document.querySelectorAll('[data-live-region]');
        Array.prototype.forEach.call(regions, function (region) {
            if (region.getAttribute('data-live-bound') === '1') {
                return;
            }
            region.setAttribute('data-live-bound', '1');
            if (region.getAttribute('data-live-active') === 'true') {
                pollLiveRegion(region);
            }
        });
    }

    document.addEventListener('submit', function (event) {
        var form = event.target;
        if (!form || !form.matches) {
            return;
        }

        if (form.matches('[data-confirm]')) {
            if (!window.confirm(form.getAttribute('data-confirm'))) {
                event.preventDefault();
                return;
            }
        }

        if (form.matches('[data-run-form]')) {
            var buttons = form.querySelectorAll('button[type="submit"]');
            Array.prototype.forEach.call(buttons, function (button) {
                button.disabled = true;
                button.textContent = 'Запускаю сбор…';
            });
        }
    });

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', initLiveRegions);
    } else {
        initLiveRegions();
    }
})();
