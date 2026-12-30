/**
 * Platform Dynamic Dashboard - Reusable Pagination
 *
 * Features:
 * - Automatic initialization
 * - Multiple pagination instances per page
 * - Configurable endpoint
 * - Previous / Next navigation
 * - Page number navigation
 * - Page size selection
 * - Preserves existing query parameters
 *
 * Dependencies: jQuery
 */

(function (window, $) {
    'use strict';

    if (!$) {
        console.error('Dashboard Pagination requires jQuery.');
        return;
    }

    window.Platform = window.Platform || {};
    window.Platform.DynamicDashboard =
        window.Platform.DynamicDashboard || {};

    const defaults = {
        page: 1,
        pageSize: 10,
        totalCount: 0,
        pageSizes: [5, 10, 20, 50, 100],
        showPageSize: true,
        maxPageButtons: 5,
        pageParam: 'PageNo',
        pageSizeParam: 'PageSize',
        contextId: null
    };

    // =========================================================
    // Helpers
    // =========================================================

    function toInteger(value, fallback) {
        const number = Number.parseInt(value, 10);

        return Number.isFinite(number) && number >= 0
            ? number
            : fallback;
    }

    function getPageNumbers(currentPage, totalPages, maxButtons) {
        if (totalPages <= maxButtons) {
            return Array.from(
                { length: totalPages },
                (_, index) => index + 1
            );
        }

        const half = Math.floor(maxButtons / 2);

        let start = Math.max(1, currentPage - half);
        let end = start + maxButtons - 1;

        if (end > totalPages) {
            end = totalPages;
            start = end - maxButtons + 1;
        }

        const pages = [];

        for (let page = start; page <= end; page++) {
            pages.push(page);
        }

        return pages;
    }

    function createButton(label, page, disabled, active, title) {
        const $button = $('<button>', {
            type: 'button',
            class: 'tdd-page-button',
            text: label,
            title: title || '',
            'aria-label': title || label,
            'data-tdd-page': page
        });

        if (disabled) {
            $button.prop('disabled', true);
            $button.addClass('disabled');
        }

        if (active) {
            $button
                .addClass('active')
                .attr('aria-current', 'page');
        }

        return $button;
    }

    function createEllipsis() {
        return $('<span>', {
            class: 'tdd-page-ellipsis',
            text: '…',
            'aria-hidden': 'true'
        });
    }

    function getPageSizes(options) {
        const sizes = Array.isArray(options.pageSizes)
            ? options.pageSizes
                .map(Number)
                .filter(size => Number.isInteger(size) && size > 0)
            : [...defaults.pageSizes];

        const currentPageSize = Number(options.pageSize);

        if (
            Number.isInteger(currentPageSize) &&
            currentPageSize > 0 &&
            !sizes.includes(currentPageSize)
        ) {
            sizes.push(currentPageSize);
        }

        return [...new Set(sizes)].sort((a, b) => a - b);
    }

    // =========================================================
    // Pagination Rendering
    // =========================================================

    function render(options) {

        options = { ...defaults, ...options };

        const page = Math.max(1, toInteger(options.page, 1));
        const pageSize = Math.max(1, toInteger(options.pageSize, 10));
        const totalCount = Math.max(0, toInteger(options.totalCount, 0));

        const calculatedTotalPages = Math.max(
            1,
            Math.ceil(totalCount / pageSize)
        );
        const totalPages = Math.max(
            1,
            toInteger(options.totalPages, calculatedTotalPages)
        );
        const hasPreviousPage = options.hasPreviousPage !== undefined
            ? Boolean(options.hasPreviousPage)
            : page > 1;
        const hasNextPage = options.hasNextPage !== undefined
            ? Boolean(options.hasNextPage)
            : page < totalPages;

        const startRecord = totalCount === 0
            ? 0
            : ((page - 1) * pageSize) + 1;

        const endRecord = Math.min(page * pageSize, totalCount);

        const $wrapper = $('<div>', {
            class: 'tdd-pagination'
        });

        // Record information
        const $info = $('<div>', {
            class: 'tdd-pagination-info',
            text: totalCount === 0
                ? 'No records'
                : `Showing ${startRecord}–${endRecord} of ${totalCount} records`
        });

        $wrapper.append($info);

        // Controls
        const $controls = $('<div>', {
            class: 'tdd-pagination-controls'
        });

        const $navigation = $('<nav>', {
            'aria-label': 'Pagination'
        });

        const $pages = $('<div>', {
            class: 'tdd-pagination-pages'
        });

        // On phones, keep pagination to Previous / Current / Next.
        const isCompact = window.matchMedia &&
            window.matchMedia('(max-width: 576px)').matches;
        const visiblePageButtons = isCompact
            ? 1
            : Math.max(1, toInteger(options.maxPageButtons, defaults.maxPageButtons));

        if (totalPages > 0) {

            // Previous
            $pages.append(
                createButton(
                    '‹',
                    page - 1,
                    !hasPreviousPage,
                    false,
                    'Previous page'
                )
            );

            const pageNumbers = getPageNumbers(
                page,
                totalPages,
                visiblePageButtons
            );

            if (!isCompact && pageNumbers[0] > 1) {
                $pages.append(
                    createButton('1', 1, false, page === 1)
                );

                if (pageNumbers[0] > 2) {
                    $pages.append(createEllipsis());
                }
            }

            pageNumbers.forEach(number => {
                $pages.append(
                    createButton(
                        String(number),
                        number,
                        false,
                        number === page,
                        `Page ${number}`
                    )
                );
            });

            if (!isCompact && pageNumbers[pageNumbers.length - 1] < totalPages) {

                if (pageNumbers[pageNumbers.length - 1] < totalPages - 1) {
                    $pages.append(createEllipsis());
                }

                $pages.append(
                    createButton(
                        String(totalPages),
                        totalPages,
                        false,
                        page === totalPages
                    )
                );
            }

            // Next
            $pages.append(
                createButton(
                    '›',
                    page + 1,
                    !hasNextPage,
                    false,
                    'Next page'
                )
            );
        }

        $navigation.append($pages);
        $controls.append($navigation);

        // Page size selector
        if (options.showPageSize) {
            const $sizeWrapper = $('<div>', {
                class: 'tdd-pagination-size'
            });

            const $label = $('<label>', {
                text: 'Rows per page',
                class: 'tdd-pagination-size-label'
            });

            const $select = $('<select>', {
                class: 'tdd-pagination-size-select',
                'aria-label': 'Rows per page'
            });

            getPageSizes(options).forEach(size => {
                const $option = $('<option>', {
                    value: size,
                    text: size
                });

                if (Number(size) === pageSize) {
                    // Must be an HTML attribute because render() is serialized to outerHTML.
                    $option.attr('selected', 'selected');
                }

                $select.append($option);
            });

            $label.append($select);
            $sizeWrapper.append($label);
            $controls.append($sizeWrapper);
        }

        $wrapper.append($controls);

        return $wrapper;
    }

    // =========================================================
    // Event Binding
    // =========================================================

    function bind(root, onPageChange) {
        const $root = $(root);

        if (!$root.length) {
            return;
        }

        // Prevent duplicate event handlers.
        $root.off('.tddPagination');

        $root.on(
            'click.tddPagination',
            '.tdd-page-button',
            function () {
                const $button = $(this);

                if ($button.prop('disabled')) {
                    return;
                }

                const page = toInteger(
                    $button.attr('data-tdd-page'),
                    1
                );

                notify($root, page, null, onPageChange);
            }
        );

        $root.on(
            'change.tddPagination',
            '.tdd-pagination-size-select',
            function () {
                const pageSize = toInteger($(this).val(), 10);

                // Reset to page 1 when page size changes.
                notify($root, 1, pageSize, onPageChange);
            }
        );
    }

    function notify($root, page, pageSize, callback) {
        const options = getContainerOptions($root);

        if (typeof callback === 'function') {
            callback({
                page: page,
                pageSize: pageSize || options.pageSize,
                contextId: options.contextId,
                container: $root
            });

            return;
        }

        navigate($root, page, pageSize || options.pageSize);
    }

    // =========================================================
    // URL Navigation
    // =========================================================

    function navigate($root, page, pageSize) {
        const options = getContainerOptions($root);

        const endpoint = options.url || window.location.href;

        let url;

        try {
            url = new URL(endpoint, window.location.href);
        } catch (error) {
            console.error('Invalid pagination URL:', endpoint, error);
            return;
        }

        // Preserve existing query parameters, such as SearchTerm.
        const currentUrl = new URL(window.location.href);

        currentUrl.searchParams.forEach((value, key) => {
            if (!url.searchParams.has(key)) {
                url.searchParams.set(key, value);
            }
        });

        url.searchParams.set(options.pageParam, page);
        url.searchParams.set(options.pageSizeParam, pageSize);

        window.location.assign(url.toString());
    }

    // =========================================================
    // Container Configuration
    // =========================================================

    function getContainerOptions($container) {
        const element = $container[0];

        return {
            page: toInteger(element.dataset.tddPage, 1),
            pageSize: toInteger(element.dataset.tddPageSize, 10),
            totalCount: toInteger(element.dataset.tddTotalCount, 0),
            totalPages: element.dataset.tddTotalPages === undefined
                ? undefined
                : toInteger(element.dataset.tddTotalPages, 0),
            hasPreviousPage: element.dataset.tddHasPreviousPage === undefined
                ? undefined
                : element.dataset.tddHasPreviousPage === 'true',
            hasNextPage: element.dataset.tddHasNextPage === undefined
                ? undefined
                : element.dataset.tddHasNextPage === 'true',

            url: element.dataset.tddUrl || null,

            pageParam: element.dataset.tddPageParam || 'PageNo',
            pageSizeParam: element.dataset.tddPageSizeParam || 'PageSize',

            contextId: element.dataset.tddContextId || null,

            showPageSize: element.dataset.tddShowPageSize !== 'false',

            maxPageButtons: toInteger(
                element.dataset.tddMaxPageButtons,
                5
            ),

            pageSizes: element.dataset.tddPageSizes
                ? element.dataset.tddPageSizes
                    .split(',')
                    .map(value => toInteger(value.trim(), 0))
                    .filter(value => value > 0)
                : defaults.pageSizes
        };
    }

    // =========================================================
    // Automatic Initialization
    // =========================================================

    function initialize(root) {
        const $scope = $(root || document);

        const $containers = $scope
            .filter('.tdd-pagination-container')
            .add($scope.find('.tdd-pagination-container'));

        $containers.each(function () {
            const $container = $(this);
            const options = getContainerOptions($container);

            $container
                .empty()
                .append(render(options));

            bind($container);
        });
    }

    // =========================================================
    // Public API
    // =========================================================

    const Pagination = {
        render: render,
        bind: bind,
        init: initialize,
        navigate: navigate
    };

    window.Platform.DynamicDashboard.Pagination = Pagination;

    // Initialize all pagination containers automatically.
    $(function () {
        initialize(document);
    });

})(window, window.jQuery);