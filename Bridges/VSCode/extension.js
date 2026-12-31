'use strict';
const vscode = require('vscode');
const fs = require('node:fs/promises');
const path = require('node:path');

function snapshot(editor) {
  const doc = editor.document;
  const title = doc.isUntitled ? 'Untitled' : path.basename(doc.uri.path);
  return {
    app: 'VS Code',
    title: title.slice(0, 100) || 'Editor selection',
    summary: [
      'Language ' + doc.languageId.slice(0, 80),
      doc.lineCount + ' lines',
      editor.selections.length + ' selections (up to 150 shown)',
      doc.isDirty ? 'Unsaved changes' : 'Saved'
    ].join(' | '),
    items: editor.selections.slice(0, 150).map(range => {
      const location = point => 'Line ' + (point.line + 1) + ', column ' + (point.character + 1);
      return range.isEmpty ? 'Cursor | ' + location(range.start)
        : location(range.start) + ' to ' + location(range.end) + ' (exclusive)';
    })
  };
}

function activate(context) {
  context.subscriptions.push(vscode.commands.registerCommand('relaydesk.exportSelection', async () => {
    const win = vscode.window;
    try {
      const editor = win.activeTextEditor;
      if (!editor) return win.showWarningMessage('Open a text editor first.');
      const text = JSON.stringify(snapshot(editor), null, 2);
      if (Buffer.byteLength(text, 'utf8') > 200000) throw new Error('Use a smaller selection.');
      const target = await win.showSaveDialog({
        title: 'Save a new RelayDesk snapshot',
        saveLabel: 'Export metadata',
        filters: { 'RelayDesk snapshot': ['json'] }
      });
      if (!target) return;
      if (target.scheme !== 'file') throw new Error('Choose a local file.');
      let file = target.fsPath;
      if (!file.toLowerCase().endsWith('.relay.json')) file = file.replace(/\.json$/i, '') + '.relay.json';
      await fs.writeFile(file, text, { flag: 'wx', encoding: 'utf8' });
      win.showInformationMessage('RelayDesk metadata saved. No source text was exported.');
    } catch (err) {
      win.showErrorMessage(err.code === 'EEXIST' ? 'Choose a new filename. The existing snapshot was preserved.' : err.message);
    }
  }));
}
module.exports = {activate, snapshot};
