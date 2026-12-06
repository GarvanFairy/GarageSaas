const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');
const source = fs.readFileSync(path.join(__dirname, '../../GarageSaas/Views/WorkQuote/AddEdit.cshtml'), 'utf8');
const code = source.match(/<script>([\s\S]*?)<\/script>/)[1];
const picker = fs.readFileSync(path.join(__dirname, '../../GarageSaas/wwwroot/js/work-item-picker.js'), 'utf8');

function screen(id, sourceVehicleId = 0) {
    const fields = new Map(), handlers = new Map(), requests = [];
    function $(selector) {
        if (typeof selector === 'function') return;
        if (typeof selector === 'object' && String(selector).startsWith('#')) selector = String(selector);
        if (!fields.has(selector)) fields.set(selector, { value: '', html: '', text: '' });
        const state = fields.get(selector);
        const element = {
            val(value) { if (arguments.length) { state.value = value; return element; } return state.value; },
            html(value) { if (arguments.length) { state.html = value; return element; } return state.html; },
            text(value) { if (arguments.length) { state.text = value; state.html = String(value).replaceAll('&', '&amp;').replaceAll('<', '&lt;').replaceAll('>', '&gt;'); return element; } return state.text; },
            on(event, ...args) { const callback = args.at(-1); const key = selector + ':' + event; handlers.set(key, [...(handlers.get(key) || []), callback]); return element; },
            prop() { return element; }, hide() { return element; }, show() { return element; },
            attr(name, value) { state.attributes ??= {}; if (arguments.length === 1) return state.attributes[name]; state.attributes[name] = value; return element; },
            empty() { state.html = ''; return element; }, append() { return element; }, modal() { return element; },
            removeAttr() { return element; }, trigger() { return element; }, removeClass() { return element; }, addClass() { return element; },
            map() { return { get() { return []; } }; }
        };
        return element;
    }
    $.getJSON = (url, data) => {
        const request = { url, data }; requests.push(request);
        const chain = { done(callback) { request.complete = callback; return chain; }, fail() { return chain; } }; return chain;
    };
    $.ajax = options => {
        requests.push(options);
        const chain = { done(callback) { options.complete = callback; return chain; }, fail() { return chain; }, always() { return chain; } };
        return chain;
    };
    $('#workQuoteId').val(String(id));
    $('#sourceVehicleId').val(String(sourceVehicleId));
    const timers = new Map(); let timerId = 0;
    const context = vm.createContext({ $, document: {}, console, window: {},
        setTimeout(callback) { timers.set(++timerId, callback); return timerId; }, clearTimeout(id) { timers.delete(id); } });
    vm.runInContext(picker, context);
    vm.runInContext(code, context);
    return { $, context, handlers, requests, flush() { const pending = [...timers.values()]; timers.clear(); pending.forEach(callback => callback()); }, run: code => vm.runInContext(code, context) };
}

const create = screen(0);
create.$('#ddlCustomer').val('10'); create.$('#ddlVehicle').val('100');
create.run('loadWorkItems([])');
assert.equal(create.requests.length, 0, 'No catalogue request on initialization');
assert.equal(create.handlers.get('#ddlVehicle:change').length, 1);
assert.equal(create.handlers.get('#btnAddWorkItem:click').length, 1);
create.$('#editWorkItemId').val('999');
create.handlers.get('#btnAddWorkItem:click')[0]();
assert.equal(create.$('#editWorkItemId').val(), '0');
create.run('selectedWorkItemIds = [1, 2]; clearWorkItems()');
assert.equal(create.run('selectedWorkItemIds.length'), 0);
create.$('#txtLabour').val('100'); create.run('recalculateTotals()');
assert.equal(create.$('#txtTotal').val(), '123.50');

const edit = screen(42);
edit.run('loadVehiclesForCustomer(10, 100, [7, 8])');
assert.equal(edit.$('#ddlVehicle').val(), 100);
assert.equal(edit.requests.length, 0);
edit.run('selectedWorkItems.set(7, { id: 7, repairInstructions: "Brake pads" }); renderSelectedWorkItems()');
assert.equal(edit.run('selectedWorkItemIds.join(",")'), '7,8');
assert.match(edit.$('#workItemsContainer').html(), /Brake pads/);
assert.equal((source.match(/id="workItemsContainer"/g) || []).length, 1);
console.log('Quote client checks passed: vehicle scoping, single handlers, add/edit reset, historical selections, consistent VAT preview.');

const input = create.handlers.get('#workItemSearch:input')[0];
create.$('#workItemSearch').val('b'); input.call('#workItemSearch'); create.flush();
assert.equal(create.requests.length, 0);
create.$('#workItemSearch').val('br'); input.call('#workItemSearch');
create.$('#workItemSearch').val('brake'); input.call('#workItemSearch'); create.flush();
assert.equal(create.requests.length, 1, 'Debounces search');
assert.equal(create.requests[0].url, '/WorkItem/SearchAvailableWorkItems');
assert.equal(create.requests[0].data.vehicleId, 100);
create.$('#workItemSearch').val('oil'); input.call('#workItemSearch'); create.flush();
create.requests[1].complete({ status: 'Success', data: [{ id: 12, repairInstructions: '<script>oil</script>' }] });
create.requests[0].complete({ status: 'Success', data: [{ id: 13, repairInstructions: 'Stale' }] });
assert.equal(create.run('workItemResults[0].id'), 12, 'Stale response ignored');
const key = create.handlers.get('#workItemSearch:keydown')[0];
key({ key: 'ArrowDown', preventDefault() {} });
assert.equal(create.run('activeWorkItemResult'), 0);
key({ key: 'Enter', preventDefault() {} });
assert.equal(create.run('getSelectedWorkItemIds().join(",")'), '12');
assert.match(create.$('#workItemsContainer').html(), /&lt;script&gt;/);
create.run('workItemResults = [{ id: 12 }]; selectWorkItem(0)');
assert.equal(create.run('getSelectedWorkItemIds().length'), 1);
create.$('#remove12').attr('data-work-item-id', '12');
create.handlers.get('#workItemsContainer:click')[0].call('#remove12');
assert.equal(create.run('getSelectedWorkItemIds().length'), 0);
create.run('workItemResults = [{ id: 15 }]'); key({ key: 'Escape' });
assert.equal(create.run('workItemResults.length'), 0);
assert.equal(create.requests.length, 2, 'Selection and removal issue no writes');
console.log('Autocomplete checks passed: no preload, minimum length, debounce, vehicle scoping, stale responses, keyboard selection/Escape, escaping, deduplication and pending removal.');

const vehicleQuote = screen(0, 100);
vehicleQuote.$('#vehicleContextToken').val('protected-context');
vehicleQuote.$('#ddlCustomer').val('10'); vehicleQuote.$('#ddlVehicle').val('100');
vehicleQuote.run('loadVehiclesForCustomer(10, 100, []); selectedWorkItemIds = [7, 8]');
assert.equal(vehicleQuote.requests.length, 0, 'Vehicle context does not reload dropdowns');
vehicleQuote.handlers.get('#btnClearCustomerVehicle:click')[0]();
assert.equal(vehicleQuote.$('#ddlCustomer').val(), '10');
assert.equal(vehicleQuote.$('#ddlVehicle').val(), 100);
vehicleQuote.run('saveWorkQuote()');
assert.equal(vehicleQuote.requests[0].url, '/WorkQuote/AddWorkQuote?sourceVehicleId=100');
const contextPayload = JSON.parse(vehicleQuote.requests[0].data);
assert.equal(contextPayload.CustomerId, 10); assert.equal(contextPayload.VehicleId, 100);
assert.deepEqual(contextPayload.WorkItemIds, [7, 8]);
console.log('Vehicle quote context checks passed: fixed selection, no dropdown reload, preserved IDs and work-item save contract.');

assert.equal(vehicleQuote.requests[0].headers['X-Vehicle-Quote-Context'], 'protected-context');
vehicleQuote.requests[0].complete({ status: 'Success' });
assert.equal(vehicleQuote.context.window.location, '/WorkItem/ForVehicle?vehicleId=100');
assert.equal((source.match(/asp-action="@\(vehicleContext != null \? "ForVehicle" : "Index"\)"/g) || []).length, 2, 'Back and Cancel retain vehicle context');
