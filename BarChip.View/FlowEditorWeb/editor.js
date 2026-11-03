import * as monaco from 'monaco-editor/editor/editor.api.js';
import 'monaco-editor/languages/definitions/csharp/register.js';
import 'monaco-editor/editor/browser/coreCommands.js';
import 'monaco-editor/editor/contrib/find/browser/findController.js';
import 'monaco-editor/features/find/register.js';
import 'monaco-editor/editor/contrib/folding/browser/folding.js';
import 'monaco-editor/editor/contrib/indentation/browser/indentation.js';
import 'monaco-editor/editor/contrib/clipboard/browser/clipboard.js';
import 'monaco-editor/editor/contrib/comment/browser/comment.js';
import 'monaco-editor/editor/contrib/hover/browser/hoverContribution.js';
import 'monaco-editor/editor/contrib/suggest/browser/suggestController.js';
import 'monaco-editor/editor/contrib/snippet/browser/snippetController2.js';
import 'monaco-editor/editor/contrib/gotoError/browser/gotoError.js';
import 'monaco-editor/editor/contrib/tokenization/browser/tokenization.js';
import './node_modules/monaco-editor/esm/vs/base/browser/ui/codicons/codicon/codicon.css';

self.MonacoEnvironment = { getWorker: () => new Worker('./editor.worker.js', { type: 'module' }) };
const editor = monaco.editor.create(document.getElementById('editor'), {
  language: 'csharp', theme: 'vs-dark', automaticLayout: true, minimap: { enabled: false },
  fontSize: 14, tabSize: 4, insertSpaces: true, scrollBeyondLastLine: false,
  wordWrap: 'on', folding: true, lineNumbers: 'on', fixedOverflowWidgets: true
});
const send = message => window.chrome?.webview?.postMessage(message);
let revision = 0;
// 界面文案由 Language 类库通过宿主消息提供，不在网页维护第二份翻译表。
let strings = null;
const setLanguage = data => {
  strings = data.strings;
  document.documentElement.lang = data.language;
  document.title = strings.title;
};
editor.onDidChangeModelContent(() => {
  revision++;
  monaco.editor.setModelMarkers(editor.getModel(), 'csharp', []);
});
monaco.languages.registerCompletionItemProvider('csharp', {
  triggerCharacters: ['.'],
  provideCompletionItems(model, position) {
    if (!strings) return { suggestions: [] };
    const word = model.getWordUntilPosition(position);
    const range = { startLineNumber: position.lineNumber, endLineNumber: position.lineNumber,
      startColumn: word.startColumn, endColumn: word.endColumn };
    const before = model.getLineContent(position.lineNumber).slice(0, position.column - 1);
    const entries = before.endsWith('Context.')
      ? [['Log', `Log(${JSON.stringify(strings.message)});`], ['GetData<T>()', 'GetData<object>()'],
         ['GetStationSettings<T>()', 'GetStationSettings<object>()'], ['WaitIfPausedAsync', 'WaitIfPausedAsync(CancellationToken)'],
         ['EndFlow', `EndFlow(${JSON.stringify(strings.message)});\nreturn;`], ['IsEndRequested', 'IsEndRequested'],
         ['SelectOutput', 'SelectOutput(FlowOutput.Success);'], ['LastError', 'LastError']]
      : before.endsWith('FlowOutput.')
        ? [['Success', 'Success'], ['ConditionNotMet', 'ConditionNotMet']]
      : before.endsWith('Hardware.')
        ? [['AcquireAsync', 'AcquireAsync(Context, new[] { new StationDeviceRequest(StationDeviceKinds.SourceMeter, "smu1") }, CancellationToken)']]
        : before.endsWith('devices.')
          ? [['GetSourceMeter', 'GetSourceMeter("smu1")'], ['GetSpectrometer', 'GetSpectrometer("osa1")'], ['GetMotionController', 'GetMotionController("motion1")']]
        : [['Context', 'Context'], ['Parameters', 'Parameters["Message"]'], ['CancellationToken', 'CancellationToken'],
           ['Hardware', 'Hardware'], [strings.acquireDevice, `using (var devices = await Hardware.AcquireAsync(Context, new[] { new StationDeviceRequest(StationDeviceKinds.SourceMeter, "smu1") }, CancellationToken)) {\n    var meter = devices.GetSourceMeter("smu1");\n    // ${strings.deviceComment}\n}`],
           [strings.acquireTwoMeters, 'using (var devices = await Hardware.AcquireAsync(Context, new[] {\n    new StationDeviceRequest(StationDeviceKinds.SourceMeter, "smu1"),\n    new StationDeviceRequest(StationDeviceKinds.SourceMeter, "smu2")\n}, CancellationToken)) {\n    var meter1 = devices.GetSourceMeter("smu1");\n    var meter2 = devices.GetSourceMeter("smu2");\n}']];
    return { suggestions: entries.map(([label, insertText]) => ({ label, insertText, range,
      kind: monaco.languages.CompletionItemKind.Snippet, detail: strings.context })) };
  }
});
window.chrome?.webview?.addEventListener('message', ({ data }) => {
  if (data.type === 'initialize') {
    setLanguage(data);
    editor.setValue(data.text ?? '');
    monaco.editor.setTheme(data.dark ? 'vs-dark' : 'vs');
    editor.focus();
  } else if (data.type === 'language') {
    setLanguage(data);
  } else if (data.type === 'theme') {
    monaco.editor.setTheme(data.dark ? 'vs-dark' : 'vs');
  } else if (data.type === 'read') {
    send({ type: 'text', requestId: data.requestId, text: editor.getValue(), revision });
  } else if (data.type === 'diagnostics' && data.revision === revision) {
    monaco.editor.setModelMarkers(editor.getModel(), 'csharp', data.items.map(item => ({
      message: item.message, severity: item.isError ? monaco.MarkerSeverity.Error : monaco.MarkerSeverity.Warning,
      startLineNumber: item.startLine, startColumn: item.startColumn,
      endLineNumber: item.endLine, endColumn: Math.max(item.endColumn, item.startColumn + 1)
    })));
  }
});
send({ type: 'ready' });
