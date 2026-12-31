// Photoshop > File > Scripts > Browse. Document metadata only.
(function () {
    if (!app.documents.length) { alert("Open a document first."); return; }
    var doc = app.activeDocument, title = String(doc.name);
    function quote(text) {
        return '"' + String(text).replace(/[\x00-\x1f]/g, " ").replace(/["\\\x7f-\uffff]/g, function (s) {
            return "\\u" + ("0000" + s.charCodeAt(0).toString(16)).slice(-4);
        }) + '"';
    }
    if (title.length > 128) { alert("Use a document name under 129 characters."); return; }
    var size = Math.round(doc.width.as("px")) + " x " + Math.round(doc.height.as("px")) + " px";
    var count = doc.layers.length + " top-level layers";
    if (!confirm("Export this document name, size and layer count?\n\n" + title + "\n" + size + "\n" + count)) return;
    var file = File.saveDialog("Save a new .relay.json file", "*.relay.json");
    if (!file) return;
    if (!/\.relay\.json$/i.test(file.name)) file = new File(file.fsName + ".relay.json");
    if (file.exists) { alert("Choose an unused file name."); return; }
    var data = '{"app":"Photoshop","title":' + quote(title) + ',"summary":"Document layout","items":[' + quote(size) + ',' + quote(count) + ']}';
    if (data.length > 200000) { alert("Export too large."); return; }
    file.encoding = "BINARY";
    if (!file.open("w")) { alert("Could not open the destination."); return; }
    var ok = file.write(data);
    file.close();
    if (!ok) alert("Export failed.");
}());
