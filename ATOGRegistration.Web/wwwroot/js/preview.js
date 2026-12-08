let currentBlobUrl = null;
let currentFileUrl = null;
let currentFileName = null;
let previewToken = 0; // guards against stale async renders

// Creates the modal if the page doesn't already contain it
function ensureModal() {
	if (document.getElementById('file-modal')) return;
	document.body.insertAdjacentHTML('beforeend', `
        <div id="file-modal" class="file-modal" style="display:none;">
            <div class="file-modal__dialog">
                <div class="file-modal__header">
                    <span id="file-modal-title" class="file-modal__title"></span>
                    <div class="file-modal__actions">
                        <button type="button" class="btn btn-sm btn-outline-primary" onclick="downloadCurrentFile()">
                            <i class="bi bi-download"></i> Download
                        </button>
                        <button type="button" class="btn-close" aria-label="Close" onclick="closePreview()"></button>
                    </div>
                </div>
                <div id="preview-container" class="file-modal__body"></div>
            </div>
        </div>`);
}

function revokeBlob() {
	if (currentBlobUrl) {
		URL.revokeObjectURL(currentBlobUrl);
		currentBlobUrl = null;
	}
}

function downloadCurrentFile() {
	if (!currentFileUrl) return;

	const a = document.createElement('a');
	a.href = currentFileUrl;
	a.download = currentFileName || '';
	a.dataset.noIntercept = '1';   // so the global click interceptor ignores it
	document.body.appendChild(a);
	a.click();
	a.remove();
}

function closePreview() {
	previewToken++;                 // invalidates any in-flight fetch
	$('#file-modal').removeClass('is-open').hide();
	$('#preview-container').empty();
	revokeBlob();
	currentFileUrl = null;
	currentFileName = null;
}

async function showPreview(fileUrl, fileName) {
	ensureModal();

	const token = ++previewToken;
	const name = (fileName || '').toLowerCase();
	const container = document.getElementById('preview-container');

	revokeBlob();
	currentFileUrl = fileUrl;
	currentFileName = fileName;

	container.innerHTML = '';
	document.getElementById('file-modal-title').textContent = fileName || '';
	$('#file-modal').addClass('is-open');

	try {
		if (name.endsWith('.pdf')) {
			const res = await fetch(fileUrl);
			if (!res.ok) throw new Error('HTTP ' + res.status);
			const blob = new Blob([await res.arrayBuffer()], { type: 'application/pdf' });
			if (token !== previewToken) return;   // modal was closed or replaced
			currentBlobUrl = URL.createObjectURL(blob);
			container.innerHTML = `<iframe src="${currentBlobUrl}"></iframe>`;
		} else if (name.endsWith('.docx')) {
			const res = await fetch(fileUrl);
			if (!res.ok) throw new Error('HTTP ' + res.status);
			const blob = await res.blob();
			if (token !== previewToken) return;
			await docx.renderAsync(blob, container);
		} else if (/\.(jpe?g|png)$/.test(name)) {
			container.innerHTML = `<img src="${fileUrl}" alt="">`;
		} else {
			container.innerHTML = '<p class="p-3">No preview available. Use the Download button.</p>';
		}
	} catch (err) {
		if (token !== previewToken) return;
		container.innerHTML = '<p class="p-3 text-danger">Unable to load preview.</p>';
		console.error(err);
	}
}

// Delegated, so it works even if the modal is created later
$(document).on('click', '#file-modal', function (e) {
	if (e.target === this) closePreview();
});

$(document).on('keydown', function (e) {
	if (e.key === 'Escape') closePreview();
});

// Global interceptor for attachment links
$(document).ready(function () {
	document.addEventListener('click', function (e) {
		const link = e.target.closest('a');
		if (!link || link.dataset.noIntercept) return;

		const name = link.getAttribute('download') || link.title || '';

		const isAttachment = link.hasAttribute('download') ||
			/\.(pdf|docx?|jpe?g|png)/i.test(link.href) ||
			link.closest('[class*="sd-file"], [class*="file"], .form-control');

		if (isAttachment) {
			e.preventDefault();
			e.stopImmediatePropagation();
			showPreview(link.href, name);
		}
	}, true);
});