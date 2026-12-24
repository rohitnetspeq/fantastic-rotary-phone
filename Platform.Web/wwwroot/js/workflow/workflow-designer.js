/* n8n-style workflow designer on Drawflow.
   The engine graph ({ nodes, connections }) is the source of truth; Drawflow only renders it.
   Each Drawflow node keeps { wfId, type, name, params } as data; outputs are mapped by position to output keys. */
(function (window, $) {
    'use strict';

    const M = window.WorkflowModel;
    const Api = window.WorkflowApi;
    const STATUS = { 0: 'Draft', 1: 'Published', 2: 'Retired', Draft: 'Draft', Published: 'Published', Retired: 'Retired' };
    const HISTORY_LIMIT = 60;

    $(function () {
        const $root = $('#wfDesigner');
        if (!$root.length) {
            return;
        }

        const canvas = document.getElementById('wfCanvas');
        const editor = new Drawflow(canvas);
        editor.reroute = true;
        editor.reroute_fix_curvature = true;
        editor.zoom_min = 0.25; // default 0.5 cannot fit long workflows
        editor.start();

        const state = {
            definition: null,
            meta: { name: '', description: '' },
            descriptors: {},
            readOnly: false,
            executions: null,           // { instance, timeline } when opened for an application
            dirty: false,
            wfToDf: {},                 // workflow node id → Drawflow id
            dfOutputs: {},              // Drawflow id → output keys (index + 1 = output_n)
            selectedWfId: null,
            fieldFormId: '',
            notifications: [],          // the workflow's own notifications on events (graph.notifications)
            history: [],
            future: [],
            mute: 0                     // > 0 while rebuilding the canvas (no history / dirty)
        };

        // ============================================================== helpers

        function toast(type, message) {
            if (window.toastr) {
                window.toastr[type](message);
            } else {
                window.alert(message);
            }
        }

        function descriptor(type) {
            return state.descriptors[type] || { type: type, label: type, category: 'Flow', icon: 'fa-square' };
        }

        function iconHtml(type) {
            const d = descriptor(type);
            return '<span class="wf-icon ' + (M.CATEGORY_CLASS[d.category] || '') + '"><i class="fa ' + M.escapeHtml(d.icon) + '"></i></span>';
        }

        function cardHtml(node) {
            const chips = M.chips(node).map(function (c) { return '<span class="wf-chip">' + M.escapeHtml(c) + '</span>'; }).join('');
            return '<div class="wf-card">' +
                '<div class="wf-card-head">' + iconHtml(node.type) +
                '<div class="wf-card-titles"><div class="wf-card-title">' + M.escapeHtml(node.name || descriptor(node.type).label) + '</div>' +
                '<div class="wf-card-sub">' + M.escapeHtml(M.summary(node)) + '</div></div></div>' +
                (chips ? '<div class="wf-card-chips">' + chips + '</div>' : '') +
                '<button type="button" class="wf-card-add" title="' + (node.type === 'end' ? 'Add a step to run after finishing (Notify / Update Fields)' : 'Add next step') + '">+</button>' +
                '</div>';
        }

        function nodeElement(dfId) {
            return document.getElementById('node-' + dfId);
        }

        function decorate(dfId, node) {
            const el = nodeElement(dfId);
            if (!el) {
                return;
            }
            const optional = M.optionalOutputs(node);
            (state.dfOutputs[dfId] || []).forEach(function (key, index) {
                const output = el.querySelector('.outputs .output_' + (index + 1));
                if (output) {
                    const label = M.outputLabel(node, key);
                    const isOptional = optional.indexOf(key) >= 0;
                    output.setAttribute('data-label', label);
                    output.setAttribute('title', isOptional
                        ? label + ' — optional arrow: Notify / Update Fields steps that run when this happens'
                        : label);
                    output.classList.toggle('wf-output-optional', isOptional);
                }
            });
            markOptionalConnections();
        }

        /** Arrows from optional ("also do") outputs are drawn dashed, so the main path stands out. */
        function markOptionalConnections() {
            const data = editor.export().drawflow.Home.data;
            Object.keys(data).forEach(function (id) {
                const optional = M.optionalOutputs({ type: data[id].data.type, params: data[id].data.params });
                (state.dfOutputs[id] || []).forEach(function (key, index) {
                    $(canvas).find('.connection.node_out_node-' + id + '.output_' + (index + 1))
                        .toggleClass('wf-conn-optional', optional.indexOf(key) >= 0);
                });
            });
        }

        function dataOf(dfId) {
            const df = editor.getNodeFromId(dfId);
            return df ? df.data : null;
        }

        function dfIdOf(wfId) {
            return state.wfToDf[wfId];
        }

        /** All workflow nodes currently on the canvas. */
        function wfNodes() {
            const data = editor.export().drawflow.Home.data;
            return Object.keys(data).map(function (id) { return data[id].data; });
        }

        function uniqueNodeId(type) {
            const existing = Object.keys(state.wfToDf);
            return M.uniqueKey(type === 'applicationSubmitted' ? 'trigger' : type, existing);
        }

        // ============================================================== graph ⇄ canvas

        function addDfNode(node, x, y) {
            const outs = M.outputs(node);
            const id = editor.addNode(node.type, M.hasInput(node.type) ? 1 : 0, outs.length, x, y,
                'wf-node wf-type-' + node.type,
                { wfId: node.id, type: node.type, name: node.name, params: node.params || {} },
                cardHtml(node));
            state.dfOutputs[id] = outs;
            state.wfToDf[node.id] = id;
            decorate(id, node);
            return id;
        }

        function connect(fromDfId, output, toDfId) {
            const index = (state.dfOutputs[fromDfId] || []).indexOf(output);
            if (index < 0 || toDfId === undefined) {
                return false;
            }
            editor.addConnection(fromDfId, toDfId, 'output_' + (index + 1), 'input_1');
            return true;
        }

        function toGraph() {
            const data = editor.export().drawflow.Home.data;
            const nodes = [];
            const connections = [];
            Object.keys(data).forEach(function (id) {
                const df = data[id];
                const node = df.data;
                nodes.push({ id: node.wfId, type: node.type, name: node.name, params: node.params || {} });
                const outs = state.dfOutputs[id] || [];
                Object.keys(df.outputs).forEach(function (outputClass) {
                    const key = outs[parseInt(outputClass.replace('output_', ''), 10) - 1];
                    df.outputs[outputClass].connections.forEach(function (c) {
                        const target = data[c.node];
                        if (key && target) {
                            connections.push({ from: node.wfId, output: key, to: target.data.wfId });
                        }
                    });
                });
            });
            return {
                schemaVersion: 1,
                code: state.definition ? state.definition.code : '',
                nodes: nodes.map(function (n) { return { id: n.id, type: n.type, name: n.name, params: n.params }; }),
                connections: connections,
                notifications: state.notifications.length ? JSON.parse(JSON.stringify(state.notifications)) : undefined
            };
        }

        function toLayout() {
            const data = editor.export().drawflow.Home.data;
            const positions = {};
            Object.keys(data).forEach(function (id) {
                positions[data[id].data.wfId] = { x: Math.round(data[id].pos_x), y: Math.round(data[id].pos_y) };
            });
            return { nodes: positions, fieldFormId: state.fieldFormId || undefined };
        }

        function loadGraph(graph, layout) {
            state.mute++;
            try {
                editor.clear();
                state.wfToDf = {};
                state.dfOutputs = {};
                state.notifications = JSON.parse(JSON.stringify(graph.notifications || []));
                const positions = (layout && layout.nodes) || {};
                let missing = false;

                (graph.nodes || []).forEach(function (node, index) {
                    const pos = positions[node.id];
                    if (!pos) {
                        missing = true;
                    }
                    node.params = node.params || {};
                    addDfNode(node, pos ? pos.x : 80 + index * 300, pos ? pos.y : 120);
                });
                (graph.connections || []).forEach(function (c) {
                    connect(dfIdOf(c.from), c.output, dfIdOf(c.to));
                });
                if (missing && (graph.nodes || []).length) {
                    autoLayout(true);
                }
            } finally {
                state.mute--;
            }
            markOptionalConnections();
            renderPalette(); // the trigger is offered only while the canvas has none
        }

        /**
         * Rebuilds a node after its outputs changed, keeping connections by output key (not by position)
         * so adding/removing actions never rewires other actions.
         */
        function rebuildNode(dfId) {
            const df = editor.getNodeFromId(dfId);
            const node = { id: df.data.wfId, type: df.data.type, name: df.data.name, params: df.data.params };
            const oldOutputs = state.dfOutputs[dfId] || [];
            const outgoing = [];
            Object.keys(df.outputs).forEach(function (outputClass) {
                const key = oldOutputs[parseInt(outputClass.replace('output_', ''), 10) - 1];
                df.outputs[outputClass].connections.forEach(function (c) { outgoing.push({ key: key, to: c.node }); });
            });
            const incoming = [];
            Object.keys(df.inputs).forEach(function (inputClass) {
                df.inputs[inputClass].connections.forEach(function (c) { incoming.push({ from: c.node, output: c.input }); });
            });

            state.mute++;
            try {
                editor.removeNodeId('node-' + dfId);
                delete state.dfOutputs[dfId];
                const newId = addDfNode(node, df.pos_x, df.pos_y);
                incoming.forEach(function (c) { editor.addConnection(c.from, newId, c.output, 'input_1'); });
                outgoing.forEach(function (c) { connect(newId, c.key, c.to); });
                markOptionalConnections();
                return newId;
            } finally {
                state.mute--;
            }
        }

        /** Applies a settings change to a node and refreshes its card (and outputs when they changed). */
        function updateNode(wfId, mutate, options) {
            const dfId = dfIdOf(wfId);
            if (dfId === undefined || state.readOnly) {
                return;
            }
            const data = dataOf(dfId);
            const node = { id: data.wfId, type: data.type, name: data.name, params: data.params || {} };
            mutate(node);
            editor.updateNodeDataFromId(dfId, { wfId: node.id, type: node.type, name: node.name, params: node.params });

            const newOutputs = M.outputs(node);
            if (newOutputs.join('\u0001') !== (state.dfOutputs[dfId] || []).join('\u0001')) {
                rebuildNode(dfId);
            } else {
                const el = nodeElement(dfId);
                if (el) {
                    el.querySelector('.drawflow_content_node').innerHTML = cardHtml(node);
                }
                decorate(dfId, node);
            }

            changed();
            if (options && options.rerender) {
                openNode(wfId);
            }
        }

        function moveNode(dfId, x, y) {
            const model = editor.drawflow.drawflow.Home.data[dfId];
            const el = nodeElement(dfId);
            if (!model || !el) {
                return;
            }
            model.pos_x = x;
            model.pos_y = y;
            el.style.left = x + 'px';
            el.style.top = y + 'px';
            editor.updateConnectionNodes('node-' + dfId);
        }

        /** Zooms and pans so every step is visible (never zooms in past 100%). */
        function fitView() {
            const data = editor.drawflow.drawflow.Home.data;
            const ids = Object.keys(data);
            if (!ids.length) {
                return;
            }
            let minX = Infinity, minY = Infinity, maxX = -Infinity, maxY = -Infinity;
            ids.forEach(function (id) {
                const el = nodeElement(id);
                const w = el ? el.offsetWidth + 110 : 350; // room for output labels
                const h = el ? el.offsetHeight : 80;
                minX = Math.min(minX, data[id].pos_x);
                minY = Math.min(minY, data[id].pos_y);
                maxX = Math.max(maxX, data[id].pos_x + w);
                maxY = Math.max(maxY, data[id].pos_y + h);
            });
            const padding = 40;
            const width = canvas.clientWidth - padding * 2;
            const height = canvas.clientHeight - padding * 2;
            const zoom = Math.max(editor.zoom_min, Math.min(1, width / (maxX - minX), height / (maxY - minY)));
            // Drawflow scales around the precanvas centre, so translate relative to that origin
            const originX = editor.precanvas.clientWidth / 2;
            const originY = editor.precanvas.clientHeight / 2;
            const x = padding + (width - (maxX - minX) * zoom) / 2 - (minX - originX) * zoom - originX;
            const y = padding + (height - (maxY - minY) * zoom) / 2 - (minY - originY) * zoom - originY;
            editor.zoom = zoom;
            editor.zoom_last_value = zoom;
            editor.canvas_x = x;
            editor.canvas_y = y;
            editor.precanvas.style.transform = 'translate(' + x + 'px, ' + y + 'px) scale(' + zoom + ')';
        }

        function autoLayout(silent) {
            const data = editor.export().drawflow.Home.data;
            const ids = Object.keys(data);
            if (!ids.length || !window.dagre) {
                return;
            }
            const g = new window.dagre.graphlib.Graph();
            g.setGraph({ rankdir: 'LR', nodesep: 60, ranksep: 110, marginx: 60, marginy: 60 });
            g.setDefaultEdgeLabel(function () { return {}; });
            ids.forEach(function (id) {
                const el = nodeElement(id);
                g.setNode(id, { width: el ? el.offsetWidth : 240, height: el ? el.offsetHeight : 80 });
            });
            ids.forEach(function (id) {
                Object.keys(data[id].outputs).forEach(function (o) {
                    data[id].outputs[o].connections.forEach(function (c) { g.setEdge(id, String(c.node)); });
                });
            });
            window.dagre.layout(g);
            g.nodes().forEach(function (id) {
                const n = g.node(id);
                moveNode(id, n.x - n.width / 2, n.y - n.height / 2);
            });
            fitView();
            if (!silent) {
                changed();
            }
        }

        // ============================================================== history / dirty

        function snapshot() {
            return JSON.stringify({ graph: toGraph(), layout: toLayout() });
        }

        let historyTimer = null;
        function changed() {
            if (state.mute > 0 || state.readOnly) {
                return;
            }
            setDirty(true);
            clearTimeout(historyTimer);
            historyTimer = setTimeout(function () {
                const snap = snapshot();
                if (state.history[state.history.length - 1] !== snap) {
                    state.history.push(snap);
                    if (state.history.length > HISTORY_LIMIT) {
                        state.history.shift();
                    }
                    state.future = [];
                }
            }, 250);
        }

        function restore(snap) {
            const parsed = JSON.parse(snap);
            loadGraph(parsed.graph, parsed.layout);
            setDirty(true);
            if (state.selectedWfId && dfIdOf(state.selectedWfId) !== undefined) {
                openNode(state.selectedWfId);
            } else {
                openWorkflowPanel();
            }
        }

        function undo() {
            if (state.readOnly || state.history.length < 2) {
                return;
            }
            state.future.push(state.history.pop());
            restore(state.history[state.history.length - 1]);
        }

        function redo() {
            if (state.readOnly || !state.future.length) {
                return;
            }
            const snap = state.future.pop();
            state.history.push(snap);
            restore(snap);
        }

        function setDirty(value) {
            state.dirty = value;
            $('#wfDirty').toggleClass('d-none', !value);
        }

        // ============================================================== drawer

        function lookups() {
            return {
                roles: Api.roles,
                permissions: Api.permissions,
                forms: Api.forms,
                stageForms: Api.stageForms,
                externalChecks: Api.externalChecks,
                users: Api.users,
                statuses: Api.statuses,
                subjectFields: Api.subjectFields,
                /** Jurisdiction levels (each a master list): { code, name, path, legacyLevel, isActive }. */
                jurisdictionLevels: function () { return Api.jurisdictionLevelsCached().then(function (res) { return res.data || []; }); },
                orgUnits: Api.orgUnits,
                designations: Api.designations,
                /** The questions of any form (e.g. a report form, for its suggested answers). */
                formFieldsOf: function (formId) {
                    return formId ? Api.formFields(formId).then(function (res) { return res.data || []; }, function () { return []; }) : Promise.resolve([]);
                },
                fields: function () {
                    return state.fieldFormId
                        ? Api.formFields(state.fieldFormId).then(function (res) { return res.data || []; })
                        : Promise.resolve([]);
                },
                /** Fields of the report forms this workflow's steps use: { path: reports.<formId>.<name>, title, inputType, type, choices, columns }. */
                reportFields: function () {
                    const ids = [];
                    const add = function (id) {
                        if (id && ids.indexOf(id) < 0) { ids.push(id); }
                    };
                    toGraph().nodes.forEach(function (n) {
                        add(n.type === 'review' && n.params ? n.params.stageFormId : null);
                        // Actions' own forms (e.g. rejection reasons) are saved as reports too
                        ((n.params && n.params.actions) || []).forEach(function (a) { add(a.formId); });
                    });
                    if (!ids.length) {
                        return Promise.resolve([]);
                    }
                    return Api.stageForms().then(function (res) {
                        const names = {};
                        (res.data || []).forEach(function (f) { names[f.value] = String(f.text || f.value).replace(/ \(v\d+\).*$/, ''); });
                        return Promise.all(ids.map(function (id) {
                            return Api.formFields(id).then(function (r) {
                                return (r.data || []).map(function (f) {
                                    return {
                                        path: 'reports.' + id + '.' + f.name, title: (names[id] || 'Report') + ': ' + (f.title || f.name), inputType: f.inputType,
                                        type: f.type, choices: f.choices, columns: f.columns
                                    };
                                });
                            }, function () { return []; });
                        }));
                    }).then(function (lists) { return [].concat.apply([], lists); }, function () { return []; });
                }
            };
        }

        function setDrawerHeader(type, title) {
            $('#wfDrawerIcon').html(type ? iconHtml(type) : '<span class="wf-icon wf-cat-flow"><i class="fa fa-diagram-project"></i></span>');
            $('#wfDrawerTitle').text(title);
        }

        function openNode(wfId) {
            const dfId = dfIdOf(wfId);
            if (dfId === undefined) {
                openWorkflowPanel();
                return;
            }
            state.selectedWfId = wfId;
            const data = dataOf(dfId);
            const node = JSON.parse(JSON.stringify({ id: data.wfId, type: data.type, name: data.name, params: data.params || {} }));
            setDrawerHeader(node.type, descriptor(node.type).label);

            window.WorkflowSettings.renderNode($('#wfDrawerBody'), {
                node: node,
                readOnly: state.readOnly,
                lookups: lookups(),
                fieldFormId: function () { return state.fieldFormId; },
                setFieldFormId: function (value) {
                    state.fieldFormId = value;
                    changed();
                    openNode(wfId);
                },
                /** Shows the workflow's own settings (e.g. to set the Form for field lists). */
                openWorkflowSettings: function () { openWorkflowPanel(); },
                nodes: function () { return wfNodes().map(function (n) { return { id: n.wfId, type: n.type, name: n.name }; }); },
                /** The step an output of this node is connected to (with its params), or null. */
                targetOf: function (output) {
                    const graph = toGraph();
                    const link = graph.connections.filter(function (c) { return c.from === wfId && c.output === output; })[0];
                    return link ? graph.nodes.filter(function (n) { return n.id === link.to; })[0] || null : null;
                },
                /** The step an output really leads to: past the Notify / Update Fields steps on the way (they still run). */
                stepOf: function (output) {
                    const graph = toGraph();
                    let id = wfId;
                    let key = output;
                    for (let i = 0; i < graph.nodes.length; i++) {
                        const link = graph.connections.filter(function (c) { return c.from === id && c.output === key; })[0];
                        const next = link ? graph.nodes.filter(function (n) { return n.id === link.to; })[0] || null : null;
                        if (!next || (next.type !== 'notify' && next.type !== 'updateFields')) {
                            return next;
                        }
                        id = next.id;
                        key = 'next';
                    }
                    return null;
                },
                update: function (mutate, options) {
                    mutate(node); // keep the drawer's copy current for subsequent edits
                    updateNode(wfId, function (target) {
                        target.name = node.name;
                        target.params = JSON.parse(JSON.stringify(node.params));
                    }, options);
                }
            });
        }

        function openWorkflowPanel() {
            state.selectedWfId = null;
            setDrawerHeader(null, state.executions ? 'Application ' + (state.executions.instance.subjectNumber || '') : 'Workflow');
            window.WorkflowSettings.renderWorkflow($('#wfDrawerBody'), {
                meta: state.meta,
                readOnly: state.readOnly,
                lookups: lookups(),
                timeline: state.executions ? state.executions.timeline : null,
                fieldFormId: function () { return state.fieldFormId; },
                setFieldFormId: function (value) {
                    state.fieldFormId = value;
                    changed();
                },
                nodes: function () { return wfNodes().map(function (n) { return { id: n.wfId, type: n.type, name: n.name }; }); },
                /** The workflow's own notifications on events: a copy, saved back with setNotifications. */
                notifications: function () { return JSON.parse(JSON.stringify(state.notifications)); },
                setNotifications: function (list, rerender) {
                    state.notifications = JSON.parse(JSON.stringify(list || []));
                    changed();
                    if (rerender) { openWorkflowPanel(); }
                },
                updateMeta: function (values) {
                    $.extend(state.meta, values);
                    $('#wfTitle').text(state.meta.name || 'Untitled workflow');
                    changed();
                }
            });
        }

        // ============================================================== palette and "+" picker

        function paletteItem(d) {
            return $('<div class="wf-palette-item"></div>')
                .attr({ draggable: 'true', 'data-node-type': d.type, title: d.description })
                .html(iconHtml(d.type) + '<span>' + M.escapeHtml(d.label) + '</span>');
        }

        function hasTrigger() {
            return wfNodes().some(function (n) { return descriptor(n.type).isTrigger; });
        }

        function renderPalette(filter) {
            const $list = $('#wfPaletteList').empty();
            const term = (filter === undefined ? $('#wfPaletteSearch').val() || '' : filter).toLowerCase();
            const groups = {};
            const triggerPresent = hasTrigger();
            Object.keys(state.descriptors).forEach(function (type) {
                const d = state.descriptors[type];
                if (d.isTrigger && triggerPresent) {
                    return; // exactly one trigger; offered again only after it was deleted
                }
                if (term && (d.label + ' ' + d.description).toLowerCase().indexOf(term) < 0) {
                    return;
                }
                (groups[d.category] = groups[d.category] || []).push(d);
            });
            const order = ['Trigger', 'Officer', 'Applicant', 'Logic', 'Automation', 'Flow'];
            Object.keys(groups).sort(function (a, b) {
                return (order.indexOf(a) + 1 || 99) - (order.indexOf(b) + 1 || 99);
            }).forEach(function (category) {
                $list.append($('<div class="wf-palette-group"></div>').text(category));
                groups[category].forEach(function (d) { $list.append(paletteItem(d)); });
            });
        }

        function canvasPoint(clientX, clientY) {
            const rect = editor.precanvas.getBoundingClientRect();
            return { x: (clientX - rect.left) / editor.zoom, y: (clientY - rect.top) / editor.zoom };
        }

        function createNode(type, x, y) {
            if (state.readOnly) {
                return null;
            }
            if (descriptor(type).isTrigger && hasTrigger()) {
                toast('info', 'A workflow has exactly one "' + descriptor(type).label + '" step.');
                return null;
            }
            const node = { id: uniqueNodeId(type), type: type, name: M.defaultName(type, descriptor(type)), params: M.defaultParams(type) };
            const dfId = addDfNode(node, x, y);
            changed();
            return dfId;
        }

        let pickerSource = null;

        function openPicker(dfId, anchor) {
            pickerSource = dfId;
            const $list = $('#wfNodePickerList').empty();
            Object.keys(state.descriptors).forEach(function (type) {
                const d = state.descriptors[type];
                if (!d.isTrigger) {
                    $list.append(paletteItem(d).attr('draggable', 'false'));
                }
            });
            const wrap = canvas.parentElement.getBoundingClientRect();
            const rect = anchor.getBoundingClientRect();
            const left = Math.min(rect.right - wrap.left + 8, wrap.width - 250);
            const top = Math.min(Math.max(rect.top - wrap.top - 20, 8), wrap.height - 330);
            $('#wfNodePicker').removeClass('d-none').css({ left: Math.max(left, 8), top: Math.max(top, 8) });
        }

        function closePicker() {
            pickerSource = null;
            $('#wfNodePicker').addClass('d-none');
        }

        /** Adds the chosen step to the right of the source and connects the first free output. */
        function addNextStep(type) {
            const source = editor.getNodeFromId(pickerSource);
            closePicker();
            if (!source) {
                return;
            }
            const newId = createNode(type, source.pos_x + 330, source.pos_y);
            const outs = state.dfOutputs[source.id] || [];
            if (newId === null || !outs.length) {
                return;
            }
            // A required output first; an optional ("also do") one only for the steps it may lead to
            const optional = M.optionalOutputs({ type: source.data.type, params: source.data.params });
            const free = function (key, i) {
                const output = source.outputs['output_' + (i + 1)];
                return key !== 'expired' && (!output || output.connections.length === 0);
            };
            let index = outs.findIndex(function (key, i) { return optional.indexOf(key) < 0 && free(key, i); });
            if (index < 0 && (type === 'notify' || type === 'updateFields')) {
                index = outs.findIndex(function (key, i) { return optional.indexOf(key) >= 0 && free(key, i); });
            }
            // Never re-point an existing arrow; if every output is taken, the new step is left for the user to wire
            if (index >= 0) {
                editor.addConnection(source.id, newId, 'output_' + (index + 1), 'input_1');
            } else {
                toast('info', 'All outputs of this step are already connected — drag an arrow to the new step.');
            }
        }

        // ============================================================== validation / execution highlighting

        function clearMarks() {
            $(canvas).find('.drawflow-node').removeClass('wf-node-error wf-node-warning wf-node-visited wf-node-current');
            $(canvas).find('.wf-node-badge').remove();
        }

        function markNode(wfId, cssClass, badgeText, badgeClass) {
            const el = nodeElement(dfIdOf(wfId));
            if (!el) {
                return;
            }
            el.classList.add(cssClass);
            if (badgeText && !el.querySelector('.wf-node-badge')) {
                $(el).append($('<span class="wf-node-badge"></span>').addClass(badgeClass || '').text(badgeText));
            }
        }

        function showIssues(result) {
            clearMarks();
            const issues = result.issues || [];
            const $list = $('#wfIssuesList').empty();
            const errors = issues.filter(function (i) { return i.severity === 0 || i.severity === 'Error'; }).length;
            $('#wfIssuesTitle').text(errors ? errors + ' problem(s) to fix before publishing' : 'No blocking problems');

            if (!issues.length) {
                $list.append($('<li class="wf-issue-ok"></li>').html('<i class="fa fa-circle-check"></i><span>The workflow is valid and can be published.</span>'));
            }
            issues.forEach(function (issue) {
                const isError = issue.severity === 0 || issue.severity === 'Error';
                const $item = $('<li></li>').addClass(isError ? 'wf-issue-error' : 'wf-issue-warning')
                    .append($('<i class="fa"></i>').addClass(isError ? 'fa-circle-xmark' : 'fa-triangle-exclamation'))
                    .append($('<span></span>').text(issue.message));
                if (issue.nodeId) {
                    $item.attr('data-node-id', issue.nodeId);
                    markNode(issue.nodeId, isError ? 'wf-node-error' : 'wf-node-warning', isError ? '!' : null);
                }
                $list.append($item);
            });
            $('#wfIssues').removeClass('d-none');
            return errors === 0;
        }

        function validate() {
            const graph = toGraph();
            return Api.validate(JSON.stringify(graph)).then(function (res) {
                const result = res.data || {};
                return filledLaterWarnings(graph).then(function (warnings) {
                    result.issues = (result.issues || []).concat(warnings);
                    return showIssues(result);
                });
            });
        }

        /** Warnings (not blocking) for "Filled later" form fields no step unlocks; the server does not know the form. */
        function filledLaterWarnings(graph) {
            return lookups().fields().then(function (fields) {
                const missing = M.filledLaterNotUnlocked(graph, fields);
                return missing.length ? [{
                    severity: 'Warning',
                    message: 'No step unlocks these "Filled later" fields, so they are never filled: '
                        + missing.map(function (f) { return f.title || f.name; }).join(', ')
                        + '. Add them to an applicant "Provide information" step or the editable fields of an officer step.'
                }] : [];
            }).catch(function () { return []; });
        }

        function highlightExecution() {
            const instance = state.executions.instance;
            (instance.visitedNodeIds || []).forEach(function (id) {
                if (id !== instance.currentNodeId) {
                    markNode(id, 'wf-node-visited');
                }
            });
            markNode(instance.currentNodeId, 'wf-node-current', currentBadgeText(instance), 'wf-badge-current');
        }

        // An after-end action (e.g. Reject after approval) changes the outcome without leaving the End step
        function currentBadgeText(instance) {
            if (!instance.completedOn) {
                return 'Now';
            }
            const timeline = state.executions.timeline || [];
            let lastEndAction = null;
            timeline.forEach(function (entry) {
                if (entry.eventType === 'Completed' || entry.eventType === 'Reopened') {
                    lastEndAction = null;
                } else if (entry.eventType === 'EndAction') {
                    lastEndAction = entry;
                }
            });
            return lastEndAction
                ? 'Ended here → ' + instance.statusName + ' (' + (lastEndAction.actionLabel || lastEndAction.actionKey) + ')'
                : 'Ended here';
        }

        // ============================================================== save / publish / versions

        function save() {
            if (state.readOnly) {
                return Promise.resolve(false);
            }
            if (!state.meta.name) {
                toast('warning', 'Enter a workflow name first.');
                return Promise.resolve(false);
            }
            return Api.save(state.definition.id, {
                name: state.meta.name,
                description: state.meta.description,
                definitionJson: JSON.stringify(toGraph()),
                layoutJson: JSON.stringify(toLayout()),
                rowVersion: state.definition.rowVersion
            }).then(function (res) {
                state.definition = res.data;
                setDirty(false);
                toast('success', res.message || 'Saved.');
                return true;
            });
        }

        function publish() {
            const proceed = function () {
                return validate().then(function (valid) {
                    if (!valid) {
                        toast('error', 'Fix the highlighted problems before publishing.');
                        return;
                    }
                    return AppDialog.confirm({
                        title: 'Publish version ' + state.definition.version,
                        message: 'New applications will use it. Published versions can no longer be edited.',
                        confirmText: 'Publish'
                    }).then(function (ok) {
                        return ok ? Api.publish(state.definition.id) : null;
                    }).then(function (res) {
                        if (!res) {
                            return;
                        }
                        setDirty(false);
                        toast('success', res.message || 'Published.');
                        window.location.href = $root.data('designer-url') + '?id=' + state.definition.id;
                    });
                });
            };
            (state.dirty ? save() : Promise.resolve(true)).then(function (saved) {
                if (saved !== false) {
                    return proceed();
                }
            }).catch(function (message) { toast('error', message); });
        }

        function newVersion() {
            Api.newVersion(state.definition.code).then(function (res) {
                window.location.href = $root.data('designer-url') + '?id=' + res.data.id;
            }).catch(function (message) { toast('error', message); });
        }

        function deleteVersion() {
            const definition = state.definition;
            AppDialog.confirm({
                title: 'Delete version ' + definition.version,
                message: 'Delete version ' + definition.version + ' of "' + definition.name + '"? This cannot be undone.',
                confirmText: 'Delete',
                variant: 'danger'
            }).then(function (ok) {
                if (ok) {
                    deleteVersionConfirmed(definition);
                }
            });
        }

        function deleteVersionConfirmed(definition) {
            Api.deleteVersion(definition.id).then(function (res) {
                setDirty(false);
                toast('success', res.message || 'Version deleted.');
                return Api.versions(definition.code).then(function (v) {
                    const remaining = v.data || [];
                    window.location.href = remaining.length
                        ? $root.data('designer-url') + '?id=' + remaining[0].id
                        : $root.data('list-url');
                });
            }).catch(function (message) { toast('error', message); });
        }

        function loadVersions() {
            return Api.versions(state.definition.code).then(function (res) {
                const $select = $('#wfVersions').empty();
                (res.data || []).forEach(function (v) {
                    const status = STATUS[v.status];
                    const label = 'v' + v.version + ' · ' + status + (v.isLatestPublished ? ' (live)' : '');
                    $select.append($('<option></option>').val(v.id).text(label));
                });
                $select.val(state.definition.id);
            });
        }

        // ============================================================== import / export

        function exportJson() {
            const payload = { graph: toGraph(), layout: toLayout() };
            const blob = new Blob([JSON.stringify(payload, null, 2)], { type: 'application/json' });
            const link = document.createElement('a');
            link.href = URL.createObjectURL(blob);
            link.download = (state.definition.code || 'workflow') + '_v' + state.definition.version + '.json';
            document.body.appendChild(link);
            link.click();
            link.remove();
            URL.revokeObjectURL(link.href);
        }

        function importJson(file) {
            const reader = new FileReader();
            reader.onload = function () {
                try {
                    const parsed = JSON.parse(reader.result);
                    const graph = parsed.graph || parsed;
                    if (!Array.isArray(graph.nodes)) {
                        throw new Error('missing nodes');
                    }
                    loadGraph(graph, parsed.layout || null);
                    changed();
                    openWorkflowPanel();
                    toast('success', 'Imported. Review and save to keep the changes.');
                } catch (e) {
                    toast('error', 'This file is not a workflow export.');
                }
            };
            reader.readAsText(file);
        }

        // ============================================================== read-only

        function applyReadOnly() {
            const status = STATUS[state.definition.status];
            state.readOnly = status !== 'Draft' || !!state.executions;
            $root.toggleClass('wf-readonly', state.readOnly);
            editor.editor_mode = state.readOnly ? 'view' : 'edit';

            const $badge = $('#wfStatusBadge').removeClass('wf-badge-draft wf-badge-published wf-badge-retired')
                .addClass('wf-badge wf-badge-' + status.toLowerCase()).text('v' + state.definition.version + ' · ' + status);
            $badge.toggleClass('rounded-pill', true);

            const $banner = $('#wfReadonlyBanner');
            if (state.executions) {
                const inst = state.executions.instance;
                $banner.removeClass('d-none').text('Viewing application ' + (inst.subjectNumber || inst.subjectId) +
                    ' — green steps were visited, the highlighted step is where it is now. Read-only.');
            } else if (state.readOnly) {
                $banner.removeClass('d-none').text('Version ' + state.definition.version + ' is ' + status.toLowerCase() +
                    ' and read-only. Create a new version to make changes; applications in progress keep using their version.');
                $('#wfNewVersion').removeClass('d-none');
            } else {
                $banner.addClass('d-none');
            }
            $('#wfDeleteVersion').toggleClass('d-none', !!state.executions || !!state.definition.isInUse);
        }

        // ============================================================== events

        editor.on('nodeCreated', function () {
            changed();
            if (state.mute === 0) {
                renderPalette();
            }
        });
        editor.on('nodeMoved', changed);
        editor.on('connectionRemoved', changed);

        editor.on('nodeRemoved', function (dfId) {
            Object.keys(state.wfToDf).forEach(function (wfId) {
                if (String(state.wfToDf[wfId]) === String(dfId)) {
                    delete state.wfToDf[wfId];
                    if (state.selectedWfId === wfId && state.mute === 0) {
                        openWorkflowPanel();
                    }
                }
            });
            if (state.mute === 0) {
                delete state.dfOutputs[dfId];
                renderPalette();
            }
            changed();
        });

        editor.on('connectionCreated', function (info) {
            if (state.mute > 0) {
                return;
            }
            // The engine follows exactly one arrow per output: a new arrow replaces the old one
            const source = editor.getNodeFromId(info.output_id);
            const connections = source.outputs[info.output_class].connections;
            if (connections.length > 1) {
                state.mute++;
                try {
                    connections.forEach(function (c) {
                        if (String(c.node) !== String(info.input_id)) {
                            editor.removeSingleConnection(info.output_id, c.node, info.output_class, c.output);
                        }
                    });
                } finally {
                    state.mute--;
                }
            }
            markOptionalConnections();
            changed();
        });

        editor.on('nodeSelected', function (dfId) {
            const data = dataOf(dfId);
            if (data) {
                openNode(data.wfId);
            }
        });

        editor.on('nodeUnselected', function () {
            if (state.selectedWfId) {
                openWorkflowPanel();
            }
        });

        // Drawflow's 'view' mode never selects nodes, so read-only versions handle clicks themselves.
        // A press that moved is a canvas pan, not a click.
        let viewPress = null;
        canvas.addEventListener('mousedown', function (e) {
            viewPress = state.readOnly ? { x: e.clientX, y: e.clientY } : null;
        });
        canvas.addEventListener('mouseup', function (e) {
            if (!viewPress || Math.abs(e.clientX - viewPress.x) > 4 || Math.abs(e.clientY - viewPress.y) > 4) {
                return;
            }
            viewPress = null;
            $(canvas).find('.drawflow-node.selected').removeClass('selected');
            const nodeEl = e.target.closest('.drawflow-node');
            const data = nodeEl ? dataOf(nodeEl.id.replace('node-', '')) : null;
            if (data) {
                nodeEl.classList.add('selected');
                openNode(data.wfId);
            } else if (state.selectedWfId) {
                openWorkflowPanel();
            }
        });

        // "+" on a card: open the next-step picker (stop Drawflow from starting a drag)
        $(canvas).on('mousedown touchstart', '.wf-card-add', function (e) { e.stopPropagation(); });
        $(canvas).on('click', '.wf-card-add', function (e) {
            e.stopPropagation();
            const id = $(this).closest('.drawflow-node').attr('id').replace('node-', '');
            openPicker(parseInt(id, 10), this);
        });
        $('#wfNodePickerList').on('click', '.wf-palette-item', function () { addNextStep($(this).data('node-type')); });
        $(document).on('mousedown', function (e) {
            if (!$(e.target).closest('#wfNodePicker, .wf-card-add').length) {
                closePicker();
            }
        });

        // Palette: drag & drop, or click to add in the middle of the view
        $('#wfPaletteList').on('dragstart', '.wf-palette-item', function (e) {
            e.originalEvent.dataTransfer.setData('text/plain', $(this).data('node-type'));
        });
        $('#wfPaletteList').on('click', '.wf-palette-item', function () {
            const rect = canvas.getBoundingClientRect();
            const point = canvasPoint(rect.left + rect.width / 2 - 120, rect.top + rect.height / 2 - 40);
            createNode($(this).data('node-type'), point.x, point.y);
        });
        canvas.addEventListener('dragover', function (e) { e.preventDefault(); });
        canvas.addEventListener('drop', function (e) {
            e.preventDefault();
            const type = e.dataTransfer.getData('text/plain');
            if (type && state.descriptors[type]) {
                const point = canvasPoint(e.clientX, e.clientY);
                createNode(type, point.x - 120, point.y - 30);
            }
        });
        $('#wfPaletteSearch').on('input', function () { renderPalette($(this).val()); });

        // Keep Drawflow's Delete handler from firing while typing in panels
        $('#wfDrawer, #wfPalette, #wfIssues, .wf-toolbar').on('keydown', function (e) { e.stopPropagation(); });

        $(document).on('keydown', function (e) {
            if (!(e.ctrlKey || e.metaKey) || $(e.target).is('input, textarea, select')) {
                return;
            }
            const key = e.key.toLowerCase();
            if (key === 'z' && !e.shiftKey) { e.preventDefault(); undo(); }
            if (key === 'y' || (key === 'z' && e.shiftKey)) { e.preventDefault(); redo(); }
            if (key === 's') { e.preventDefault(); save().catch(function (m) { toast('error', m); }); }
        });

        $('#wfUndo').on('click', undo);
        $('#wfRedo').on('click', redo);
        $('#wfLayout').on('click', function () { autoLayout(false); });
        $('#wfZoomIn').on('click', function () { editor.zoom_in(); });
        $('#wfZoomOut').on('click', function () { editor.zoom_out(); });
        $('#wfZoomReset').on('click', fitView);
        $('#wfExport').on('click', exportJson);
        $('#wfImport').on('click', function () { $('#wfImportFile').val('').trigger('click'); });
        $('#wfImportFile').on('change', function () { if (this.files.length) { importJson(this.files[0]); } });
        $('#wfValidate').on('click', function () { validate().catch(function (m) { toast('error', m); }); });
        $('#wfSave').on('click', function () { save().catch(function (m) { toast('error', m); }); });
        $('#wfPublish').on('click', publish);
        $('#wfNewVersion').on('click', newVersion);
        $('#wfDeleteVersion').on('click', deleteVersion);
        $('#wfIssuesClose').on('click', function () { $('#wfIssues').addClass('d-none'); });
        $('#wfIssuesList').on('click', 'li[data-node-id]', function () { openNode($(this).data('node-id')); });
        $('#wfVersions').on('change', function () {
            const id = $(this).val();
            const $select = $(this);
            if (!id || id === state.definition.id) {
                $select.val(state.definition.id);
                return;
            }
            const confirmed = !state.dirty ? Promise.resolve(true)
                : AppDialog.confirm({ title: 'Unsaved changes', message: 'Discard unsaved changes?', confirmText: 'Discard', variant: 'danger' });
            confirmed.then(function (ok) {
                if (ok) {
                    setDirty(false);
                    window.location.href = $root.data('designer-url') + '?id=' + id;
                } else {
                    $select.val(state.definition.id);
                }
            });
        });

        window.addEventListener('beforeunload', function (e) {
            if (state.dirty) {
                e.preventDefault();
                e.returnValue = '';
            }
        });

        // ============================================================== load

        function parseJson(text) {
            try {
                return text ? JSON.parse(text) : null;
            } catch (e) {
                return null;
            }
        }

        function load() {
            const subjectId = $root.data('subject-id');
            let definitionId = $root.data('definition-id');

            const executionsPromise = subjectId
                ? Promise.all([Api.instance(subjectId), Api.timeline(subjectId)]).then(function (results) {
                    state.executions = { instance: results[0].data, timeline: results[1].data || [] };
                    definitionId = state.executions.instance.definitionId;
                })
                : Promise.resolve();

            Promise.all([Api.nodeTypes(), executionsPromise])
                .then(function (results) {
                    (results[0].data || []).forEach(function (d) { state.descriptors[d.type] = d; });
                    renderPalette('');
                    return Api.definition(definitionId);
                })
                .then(function (res) {
                    state.definition = res.data;
                    state.meta = { name: res.data.name, description: res.data.description || '' };
                    $('#wfTitle').text(res.data.name);
                    $('#wfCode').text(res.data.code);

                    const graph = parseJson(res.data.definitionJson) || { nodes: [], connections: [] };
                    const layout = parseJson(res.data.layoutJson) || {};
                    state.fieldFormId = layout.fieldFormId || '';

                    applyReadOnly();
                    loadGraph(graph, layout);
                    fitView();
                    state.history = [snapshot()];
                    setDirty(false);

                    if (state.executions) {
                        highlightExecution();
                    }
                    openWorkflowPanel();
                    loadVersions();

                    // Default the field list to the form of a service using this workflow
                    if (!state.fieldFormId) {
                        Api.services().then(function (s) {
                            const service = (s.data || []).find(function (x) { return x.workflowCode === state.definition.code && x.formId; });
                            if (service) {
                                state.fieldFormId = service.formId;
                                if (!state.selectedWfId) {
                                    openWorkflowPanel();
                                }
                            }
                        }).catch(function () { });
                    }
                })
                .catch(function (message) {
                    $('#wfTitle').text('Could not load the workflow');
                    toast('error', message);
                });
        }

        load();
    });
})(window, jQuery);
