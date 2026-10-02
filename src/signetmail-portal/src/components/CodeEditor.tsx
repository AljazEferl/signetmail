import { defaultKeymap, history, historyKeymap, indentWithTab } from "@codemirror/commands";
import { css } from "@codemirror/lang-css";
import { html } from "@codemirror/lang-html";
import { bracketMatching, defaultHighlightStyle, indentOnInput, syntaxHighlighting } from "@codemirror/language";
import { EditorState, type Extension } from "@codemirror/state";
import { Decoration, type DecorationSet, drawSelection, EditorView, highlightActiveLine, keymap, lineNumbers, MatchDecorator, placeholder, ViewPlugin, type ViewUpdate } from "@codemirror/view";
import { forwardRef, useEffect, useImperativeHandle, useRef } from "react";

export type CodeLanguage = "html" | "css" | "text";

export interface CodeEditorHandle {
  /** Vstavi besedilo na mesto kazalca (ali zamenja izbor). */
  insert: (text: string) => void;
  focus: () => void;
}

const liquidMatcher = new MatchDecorator({
  regexp: /\{\{[\s\S]*?\}\}|\{%[\s\S]*?%\}/g,
  decoration: Decoration.mark({ class: "cm-liquid" }),
});

/** Liquid ({{ polje }}, {% pogoj %}) je v kodi obarvan, da se loči od HTML. */
const liquidHighlight = ViewPlugin.fromClass(
  class {
    decorations: DecorationSet;
    constructor(view: EditorView) {
      this.decorations = liquidMatcher.createDeco(view);
    }
    update(update: ViewUpdate) {
      this.decorations = liquidMatcher.updateDeco(update, this.decorations);
    }
  },
  { decorations: (plugin) => plugin.decorations },
);

const theme = EditorView.theme({
  "&": { fontSize: "12.5px", border: "1px solid var(--colorNeutralStroke1)", borderRadius: "4px", backgroundColor: "var(--colorNeutralBackground1)" },
  "&.cm-focused": { outline: "2px solid var(--colorBrandStroke1)" },
  ".cm-scroller": { fontFamily: '"Cascadia Code", Consolas, "Courier New", monospace', lineHeight: "1.5", minHeight: "380px", maxHeight: "68vh", overflow: "auto" },
  ".cm-gutters": { backgroundColor: "var(--colorNeutralBackground2)", color: "var(--colorNeutralForeground3)", border: "none" },
  ".cm-liquid": { backgroundColor: "#fff1b8", borderRadius: "3px", color: "#5c3d00" },
});

/**
 * Urejevalnik kode (CodeMirror 6): HTML, CSS ali navadno besedilo, z barvanjem Liquid in številkami vrstic.
 * Nalaga se leno (glej EditorPage), da portal na ostalih straneh ni težji.
 */
const CodeEditor = forwardRef<
  CodeEditorHandle,
  { value: string; onChange: (value: string) => void; language: CodeLanguage; label: string; readOnly?: boolean; placeholderText?: string }
>(function CodeEditor({ value, onChange, language, label, readOnly = false, placeholderText }, ref) {
  const host = useRef<HTMLDivElement>(null);
  const view = useRef<EditorView | null>(null);
  const changeRef = useRef(onChange);
  changeRef.current = onChange;

  useEffect(() => {
    const extensions: Extension[] = [
      lineNumbers(),
      history(),
      drawSelection(),
      highlightActiveLine(),
      indentOnInput(),
      bracketMatching(),
      syntaxHighlighting(defaultHighlightStyle, { fallback: true }),
      keymap.of([...defaultKeymap, ...historyKeymap, indentWithTab]),
      EditorView.lineWrapping,
      liquidHighlight,
      theme,
      EditorState.tabSize.of(2),
      EditorView.contentAttributes.of({ "aria-label": label }),
      EditorState.readOnly.of(readOnly),
      EditorView.updateListener.of((update) => {
        if (update.docChanged) changeRef.current(update.state.doc.toString());
      }),
    ];
    if (language === "html") extensions.push(html());
    if (language === "css") extensions.push(css());
    if (placeholderText) extensions.push(placeholder(placeholderText));

    const editor = new EditorView({ state: EditorState.create({ doc: value, extensions }), parent: host.current! });
    view.current = editor;
    return () => {
      editor.destroy();
      view.current = null;
    };
    // Urejevalnik se ustvari na novo ob spremembi jezika/oznake; vrednost se usklajuje v naslednjem efektu.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [language, label, readOnly, placeholderText]);

  // Spremembo od zunaj (npr. vstavljanje polja ali povrnitev verzije) prenesemo v urejevalnik.
  useEffect(() => {
    const editor = view.current;
    if (editor && editor.state.doc.toString() !== value) {
      editor.dispatch({ changes: { from: 0, to: editor.state.doc.length, insert: value } });
    }
  }, [value]);

  useImperativeHandle(ref, () => ({
    insert: (text) => {
      const editor = view.current;
      if (!editor) return;
      const { from, to } = editor.state.selection.main;
      editor.dispatch({ changes: { from, to, insert: text }, selection: { anchor: from + text.length }, scrollIntoView: true });
      editor.focus();
    },
    focus: () => view.current?.focus(),
  }));

  return <div ref={host} className="code-editor" />;
});

export default CodeEditor;
