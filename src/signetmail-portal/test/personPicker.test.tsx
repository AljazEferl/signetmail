import { FluentProvider, webLightTheme } from "@fluentui/react-components";
import { act, cleanup, fireEvent, render, screen } from "@testing-library/react";
import { useState } from "react";
import { flushSync } from "react-dom";
import { createRoot } from "react-dom/client";
import { afterEach, describe, expect, it, vi } from "vitest";
import { PersonPicker } from "../src/components/common";

// PersonPicker potrebuje usePortal().api.directory — nadomestimo samo to.
vi.mock("../src/lib/context", () => ({
  usePortal: () => ({ api: { directory: vi.fn().mockResolvedValue([]) } }),
}));

function Host({ onValue }: { onValue: (v: string) => void }) {
  const [value, setValue] = useState("");
  return (
    <FluentProvider theme={webLightTheme}>
      <PersonPicker
        value={value}
        onChange={(v) => {
          setValue(v);
          onValue(v);
        }}
      />
      <button onClick={() => setValue("")}>počisti</button>
    </FluentProvider>
  );
}

afterEach(cleanup);

describe("PersonPicker", () => {
  it("keeps text typed right after mount", async () => {
    // Izris brez act(), vpis takoj po prikazu. Tekme z efekti v jsdom ne ponovi zanesljivo —
    // pravo varovalo je e2e test na strani Dostop (--repeat-each=3).
    (globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = false;
    const container = document.createElement("div");
    document.body.appendChild(container);
    const root = createRoot(container);
    const onValue = vi.fn();

    flushSync(() => root.render(<Host onValue={onValue} />));
    const input = container.querySelector("input")!;
    fireEvent.change(input, { target: { value: "spela" } });
    await new Promise((r) => setTimeout(r, 50));

    expect(input.value).toBe("spela");
    expect(onValue).toHaveBeenLastCalledWith("spela");

    root.unmount();
    container.remove();
    (globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  });

  it("follows the parent when it clears the value", async () => {
    render(<Host onValue={() => {}} />);
    fireEvent.change(screen.getByRole("combobox"), { target: { value: "ana" } });

    await act(async () => {
      fireEvent.click(screen.getByText("počisti"));
    });

    expect(screen.getByRole("combobox")).toHaveProperty("value", "");
  });
});
