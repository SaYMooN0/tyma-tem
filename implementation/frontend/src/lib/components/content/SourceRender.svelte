<script module lang="ts">
  let mermaidEngine: Promise<typeof import("mermaid").default> | undefined;

  function loadMermaid() {
    return (mermaidEngine ??= import("mermaid").then(({ default: mermaid }) => {
      mermaid.initialize({
        startOnLoad: false,
        securityLevel: "strict",
        suppressErrorRendering: true,
        htmlLabels: false,
        theme: "neutral"
      });
      return mermaid;
    }));
  }
</script>

<script lang="ts">
  import katex from "katex";
  import type { RenderedSource, SourceKind } from "./types";

  interface Props {
    kind: SourceKind;
    source: string;
    onResult: (source: string, result: RenderedSource) => void;
  }

  let { kind, source, onResult }: Props = $props();

  $effect(() => {
    const current = source;
    if (!current.trim()) return;
    if (kind === "formula") {
      try {
        const html = katex.renderToString(current, {
          displayMode: true,
          throwOnError: true,
          trust: false,
          maxExpand: 500,
          maxSize: 20
        });
        onResult(current, { status: "ready", html });
      } catch {
        onResult(current, {
          status: "error",
          message: "Не удалось прочитать формулу. Проверьте синтаксис LaTeX."
        });
      }
      return;
    }
    let cancelled = false;
    const timer = setTimeout(async () => {
      const container = document.createElement("div");
      container.style.cssText = "position:fixed;left:0;top:0;visibility:hidden;pointer-events:none";
      document.body.append(container);
      try {
        const mermaid = await loadMermaid();
        if (cancelled) return;
        const { svg } = await mermaid.render(`diagram-${crypto.randomUUID()}`, current, container);
        if (!cancelled) onResult(current, { status: "ready", html: svg });
      } catch {
        if (!cancelled) {
          onResult(current, {
            status: "error",
            message: "Не удалось построить диаграмму. Проверьте синтаксис Mermaid."
          });
        }
      } finally {
        container.remove();
      }
    }, 170);
    return () => {
      cancelled = true;
      clearTimeout(timer);
    };
  });
</script>
