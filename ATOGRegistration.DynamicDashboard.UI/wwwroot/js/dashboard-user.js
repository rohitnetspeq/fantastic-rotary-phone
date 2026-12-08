/**
 * Dashboard User View - Layout & Widget Management
 * 
 * Handles:
 * - Widget preview rendering (inherited from base)
 * - Grid layout drag/drop/resize (inherited from base)
 * - Layout change detection (user-specific smart logic)
 * - Save layout functionality (user-specific endpoint)
 * 
 * Differences from admin:
 * - No add/remove widget functionality
 * - Users can only rearrange and resize
 * - Save Layout button appears only when changes detected
 * - Tracks original layout state for intelligent change detection
 * 
 * Extends: DashboardManagerBase
 */

(function () {
    'use strict';

    class DashboardUserManager extends DashboardManagerBase {
        constructor(config) {
            super(config);

            this.originalState = (config.widgets || []).map(w => ({
                dashboardWidgetID: Number(w.DashboardWidgetID),
                gridX: Number(w.GridX),
                gridY: Number(w.GridY),
                gridWidth: Number(w.GridWidth),
                gridHeight: Number(w.GridHeight)
            }));
        }

        // =====================================================
        // Layout Change Detection (Override for User)
        // =====================================================

        /**
         * Handle grid change event with smart detection
         * Only shows save button if actual changes detected
         */
        onGridChange() {
            if (this.initializing || !this.isEditable()) {
                return;
            }

            const currentState = this.mapGridToPlacement();

            this.layoutChanged = this.hasLayoutChanged(
                this.originalState,
                currentState
            );

            if (this.layoutChanged) {
                this.$saveLayoutButton
                    .removeClass('d-none')
                    .removeClass('btn-success')
                    .addClass('btn-warning');
            } else {
                this.$saveLayoutButton.addClass('d-none');
            }
        }

        /**
         * Smart change detection - compares original vs current state
         * Returns false if user moved things back to original positions
         * @param {Array} original - Original layout state
         * @param {Array} current - Current layout state
         * @returns {boolean} True if actual changes detected
         */
        hasLayoutChanged(original, current) {
            if (original.length !== current.length) return true;

            return original.some((origItem) => {
                const currItem = current.find(c => c.dashboardWidgetID === origItem.dashboardWidgetID);
                if (!currItem) return true;

                return origItem.gridX !== currItem.gridX ||
                    origItem.gridY !== currItem.gridY ||
                    origItem.gridWidth !== currItem.gridWidth ||
                    origItem.gridHeight !== currItem.gridHeight;
            });
        }

        // =====================================================
        // Save Layout (Override for User)
        // =====================================================

        /**
         * Get user save layout endpoint
         * @returns {string} User save layout URL
         */
        getSaveLayoutUrl() {
            return this.$grid.data('save-layout-url');
        }

        /**
         * Handle successful layout save (user needs to update original state)
         * @param {Array} placements - Saved placements
         */
        onSaveLayoutSuccess(placements) {
            // Update original state to match saved state
            // This enables smart detection for future changes
            this.originalState.length = 0;
            this.originalState.push(...placements);
            this.onGridChange();
            // Call parent implementation for button state and toast
            super.onSaveLayoutSuccess(placements);
        }
    }

    // =====================================================
    // Initialize on Document Ready
    // =====================================================

    $(function () {
        const $grid = $('#dashboardGrid');
        if (!$grid.length) {
            return; // Not on dashboard user page
        }

        const config = {
            dashboardId: $grid.data('dashboard-id'),
            widgets: $grid.data('widgets'),
            antiForgeryToken: $('input[name="__RequestVerificationToken"]').val(),
            $grid: $grid,
            $saveLayoutButton: $('#btnSaveLayout')
        };

        // Initialize dashboard user manager
        window.dashboardUserManager = new DashboardUserManager(config);
    });

})();