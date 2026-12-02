// Pending quote selections are saved only by the existing quote Save operation.
let selectedWorkItems = new Map();
let workItemSearchTimer, workItemSearchRequest, workItemSearchVersion = 0;
let workItemResults = [], activeWorkItemResult = -1;

function resetWorkItemSearch() {
    clearTimeout(workItemSearchTimer);
    workItemSearchVersion++;
    if (workItemSearchRequest?.abort) workItemSearchRequest.abort();
    workItemResults = [];
    activeWorkItemResult = -1;
    $("#workItemResults").prop("hidden", true).empty();
    $("#workItemSearch").attr("aria-expanded", "false").removeAttr("aria-activedescendant");
    $("#workItemSearchStatus").text("");
}

function loadWorkItems(selectedIds) {
    resetWorkItemSearch();
    $("#workItemSearch").val("");
    selectedWorkItemIds = [...new Set((selectedIds || []).map(Number).filter(id => id > 0))];
    renderSelectedWorkItems();
}

function renderSelectedWorkItems() {
    const html = selectedWorkItemIds.map(id => {
        const item = selectedWorkItems.get(id);
        const description = item?.repairInstructions ?? item?.RepairInstructions ?? "";
        return `<div class="col-12 mb-2"><div class="border rounded p-3">
            <div class="d-flex flex-wrap justify-content-between align-items-start">
                <strong>Work item #${id}</strong>
                <div><button type="button" class="btn btn-sm btn-outline-secondary edit-work-item mr-2"
                    data-work-item-id="${id}" data-repair-instructions="${escapeHtmlAttribute(description)}">Edit</button>
                <button type="button" class="btn btn-sm btn-outline-danger remove-work-item" data-work-item-id="${id}"
                    aria-label="Remove work item #${id}">Remove</button></div>
            </div><div class="small text-muted text-break mt-2">${escapeHtml(description || "No repair instructions entered.")}</div>
        </div></div>`;
    }).join("");
    $("#workItemsContainer").html(html || '<div class="col-12 text-muted">No work items selected.</div>');
    updateSelectedCount();
}

function escapeHtml(value) { return $("<div>").text(value || "").html(); }
function getSelectedWorkItemIds() { return [...selectedWorkItemIds]; }
function updateSelectedCount() {
    $("#selectedWorkItemCount").text(`${selectedWorkItemIds.length} selected`);
}

function selectWorkItem(index) {
    const item = workItemResults[index];
    if (!item) return;
    const id = Number(item.id ?? item.Id);
    if (!selectedWorkItemIds.includes(id)) selectedWorkItemIds.push(id);
    selectedWorkItems.set(id, item);
    $("#workItemSearch").val("");
    resetWorkItemSearch();
    renderSelectedWorkItems();
    $("#workItemSearch").trigger("focus");
}

function highlightWorkItem(index) {
    activeWorkItemResult = index;
    $("#workItemResults [role=option]").removeClass("active").attr("aria-selected", "false");
    if (index >= 0) {
        const option = $("#workItemResult-" + index);
        option.addClass("active").attr("aria-selected", "true");
        $("#workItemSearch").attr("aria-activedescendant", "workItemResult-" + index);
        option[0]?.scrollIntoView?.({ block: "nearest" });
    }
}

$("#workItemSearch").on("input", function () {
    resetWorkItemSearch();
    const term = ($(this).val() || "").trim();
    if (term.length < 2) return;
    const vehicleId = Number($("#ddlVehicle").val());
    if (!isEditMode && !vehicleId) {
        $("#workItemSearchStatus").text("Select a vehicle before searching.");
        return;
    }
    const version = workItemSearchVersion;
    workItemSearchTimer = setTimeout(function () {
        $("#workItemSearchStatus").text("Searching work items...");
        workItemSearchRequest = $.getJSON("/WorkItem/SearchAvailableWorkItems", { term, vehicleId: isEditMode ? null : vehicleId })
            .done(function (response) {
                if (version !== workItemSearchVersion) return;
                if (response.status !== "Success") {
                    $("#workItemSearchStatus").text("Search failed. Please try again.");
                    return;
                }
                workItemResults = (response.data || []).filter(item => !selectedWorkItemIds.includes(Number(item.id ?? item.Id)));
                $("#workItemSearchStatus").text(workItemResults.length ? `${workItemResults.length} results. Use arrow keys and Enter to select.` : "No matching work items found.");
                $("#workItemResults").html(workItemResults.map((item, index) =>
                    `<div id="workItemResult-${index}" role="option" aria-selected="false" data-result-index="${index}"
                        class="list-group-item list-group-item-action text-break" style="cursor: pointer;">
                        <strong>Work item #${Number(item.id ?? item.Id)}</strong>
                        <div class="small">${escapeHtml(item.repairInstructions ?? item.RepairInstructions ?? "")}</div></div>`).join(""))
                    .prop("hidden", !workItemResults.length);
                $("#workItemSearch").attr("aria-expanded", workItemResults.length ? "true" : "false");
            }).fail(function (_, status) {
                if (version === workItemSearchVersion && status !== "abort") $("#workItemSearchStatus").text("Search failed. Please try again.");
            });
    }, 300);
}).on("keydown", function (event) {
    if (event.key === "Escape" || event.key === "Tab") { resetWorkItemSearch(); return; }
    if (!workItemResults.length) return;
    if (event.key === "ArrowDown" || event.key === "ArrowUp") {
        event.preventDefault();
        const index = activeWorkItemResult < 0 ? (event.key === "ArrowDown" ? 0 : workItemResults.length - 1) :
            (activeWorkItemResult + (event.key === "ArrowDown" ? 1 : -1) + workItemResults.length) % workItemResults.length;
        highlightWorkItem(index);
    } else if (event.key === "Enter" && activeWorkItemResult >= 0) {
        event.preventDefault(); selectWorkItem(activeWorkItemResult);
    }
});
$("#workItemResults").on("mousedown", "[role=option]", function (event) {
    event.preventDefault(); selectWorkItem(Number($(this).attr("data-result-index")));
});
$(document).on("click", function (event) {
    if (!$(event.target).closest("#workItemResults, #workItemSearch").length) resetWorkItemSearch();
});
$("#workItemsContainer").on("click", ".remove-work-item", function () {
    const id = Number($(this).attr("data-work-item-id"));
    selectedWorkItemIds = selectedWorkItemIds.filter(value => value !== id);
    renderSelectedWorkItems();
});
