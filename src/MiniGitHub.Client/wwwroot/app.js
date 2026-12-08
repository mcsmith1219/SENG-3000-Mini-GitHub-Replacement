// Small browser helpers the Blazor pages call through JS interop.
window.miniGitHub = {
    // Wraps the selected text of a textarea in Markdown syntax and returns the new value.
    wrap: function (id, before, after, placeholder) {
        const el = document.getElementById(id);
        if (!el) return null;
        const start = el.selectionStart, end = el.selectionEnd;
        const selected = el.value.substring(start, end) || placeholder;
        el.value = el.value.substring(0, start) + before + selected + after + el.value.substring(end);
        el.focus();
        el.setSelectionRange(start + before.length, start + before.length + selected.length);
        return el.value;
    },
    // Saves text as a file in the browser.
    download: function (fileName, contentType, text) {
        const blob = new Blob([text], { type: contentType });
        const url = URL.createObjectURL(blob);
        const a = document.createElement("a");
        a.href = url;
        a.download = fileName;
        document.body.appendChild(a);
        a.click();
        a.remove();
        URL.revokeObjectURL(url);
    }
};
