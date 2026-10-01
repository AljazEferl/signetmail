import { describe, expect, it } from "vitest";
import { clickRate, lastDays } from "../src/pages/CampaignsPage";

describe("clickRate", () => {
  it("shows a dash when nothing was inserted yet", () => {
    expect(clickRate(0, 0, "en-GB")).toBe("–");
    expect(clickRate(5, 0, "en-GB")).toBe("–");
  });

  it("formats the share with the locale's decimal separator", () => {
    expect(clickRate(1, 2, "en-GB")).toBe("50 %");
    expect(clickRate(32, 1000, "sl-SI")).toBe("3,2 %");
  });
});

describe("lastDays", () => {
  it("fills days without data with zeros and keeps the order", () => {
    const today = new Date(Date.UTC(2026, 9, 3, 15, 0, 0));
    const days = lastDays([{ day: "2026-10-02", served: 4, clicks: 1 }], 3, today);
    expect(days).toEqual([
      { day: "2026-10-01", served: 0, clicks: 0 },
      { day: "2026-10-02", served: 4, clicks: 1 },
      { day: "2026-10-03", served: 0, clicks: 0 },
    ]);
  });
});
