import { describe, expect, it } from "vitest";
import { fromLocalInput, toLocalInput } from "../src/lib/schedule";

describe("rule schedule inputs", () => {
  it("round-trips an instant through the local datetime-local value", () => {
    const iso = "2026-10-05T08:00:00.000Z";
    const local = toLocalInput(iso);
    expect(local).toMatch(/^\d{4}-\d\d-\d\dT\d\d:\d\d$/);
    expect(fromLocalInput(local)).toBe(iso);
  });

  it("treats a timestamp without a zone as UTC (as the API returns it from SQLite)", () => {
    expect(toLocalInput("2026-10-05T08:00:00")).toBe(toLocalInput("2026-10-05T08:00:00Z"));
  });

  it("maps empty and invalid input to empty / null", () => {
    expect(toLocalInput(null)).toBe("");
    expect(toLocalInput("")).toBe("");
    expect(toLocalInput("not a date")).toBe("");
    expect(fromLocalInput("")).toBeNull();
    expect(fromLocalInput("nonsense")).toBeNull();
  });
});
