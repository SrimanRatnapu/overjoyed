import AxeBuilder from "@axe-core/playwright";
import { expect, test, type Page } from "@playwright/test";

const PAGES = ["Home", "Modules", "Controller designer", "Settings", "Profiles", "Help"];

async function open(page: Page) {
  await page.goto("/");
  await page.evaluate(() => localStorage.clear());
  await page.reload();
  await expect(page.getByRole("button", { name: "Start" })).toBeEnabled();
}

async function axe(page: Page, label: string) {
  // @axe-core/playwright ships its own playwright-core types; the page is the same object.
  const results = await new AxeBuilder({ page: page as never }).analyze();
  const summary = results.violations.map((v) => `${v.id}: ${v.help} (${v.nodes.map((n) => n.target.join(" ")).join(", ")})`);
  expect(summary, `axe on ${label}`).toEqual([]);
}

test.describe("accessibility", () => {
  for (const theme of ["Dark", "Light", "High contrast"]) {
    test(`no axe failures on any page, ${theme} theme`, async ({ page }) => {
      await open(page);
      await page.getByRole("button", { name: "Settings" }).click();
      await page.getByRole("radio", { name: theme }).check();
      for (const name of PAGES) {
        await page.getByRole("navigation", { name: "Hub" }).getByRole("button", { name }).click();
        await axe(page, `${name} (${theme})`);
      }
    });
  }

  test("no axe failures at the biggest text size while running", async ({ page }) => {
    await open(page);
    await page.getByRole("button", { name: "Settings" }).click();
    await page.getByLabel("Text size").fill("200");
    await page.keyboard.press("Alt+s");
    for (const name of PAGES) {
      await page.getByRole("navigation", { name: "Hub" }).getByRole("button", { name }).click();
      await axe(page, `${name} (200%)`);
    }
  });

  test("moving to a page puts focus on its heading", async ({ page }) => {
    await open(page);
    await page.getByRole("button", { name: "Profiles" }).click();
    await expect(page.getByRole("heading", { level: 2, name: "Profiles" })).toBeFocused();
  });
});

test.describe("keyboard only", () => {
  test("start with Alt+S, press a dial slice with an arrow key, stop releases it", async ({ page }) => {
    await open(page);
    await page.getByRole("combobox", { name: "Layout" }).selectOption({ label: "Shotgun King" });
    await page.keyboard.press("Alt+s");
    await expect(page.getByRole("status")).toContainText("Started: Shotgun King");
    await page.getByRole("group", { name: "Dial" }).focus();
    await page.keyboard.down("ArrowUp");
    const held = page.getByRole("complementary", { name: /mock bridge/ }).locator(".held");
    await expect(held).toContainText("xbox.LeftStick.Up");
    await expect(page.getByText("Pressed: north.")).toBeVisible();
    await page.keyboard.press("Alt+s");
    await expect(page.getByRole("status")).toContainText("Everything is released");
    await expect(held).toHaveCount(0);
  });

  test("hovering the dial presses a slice, and leaving releases it", async ({ page }) => {
    await open(page);
    await page.keyboard.press("Alt+s");
    const box = (await page.locator("svg.dial").boundingBox())!;
    await page.mouse.move(box.x + box.width / 2 + box.width * 0.35, box.y + box.height / 2);
    await expect(page.locator(".held")).toContainText("keyboard.D");
    await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2);
    await expect(page.locator(".held")).toHaveCount(0);
  });

  test("a game coming to the front switches the layout", async ({ page }) => {
    await open(page);
    await page.getByLabel("Program in front").selectOption("ShotgunKing");
    await page.getByRole("button", { name: "Bring it to the front" }).click();
    await expect(page.getByRole("combobox", { name: "Layout" })).toHaveValue("shotgun-king");
    await expect(page.getByRole("status")).toContainText("switched to Shotgun King");
  });

  test("make a new layout in the controller designer", async ({ page }) => {
    await open(page);
    await page.getByRole("button", { name: "Controller designer" }).click();
    await page.getByRole("button", { name: "New layout", exact: true }).click();
    await page.getByLabel("Name").fill("My test game");
    await page.getByLabel("Games that switch to it").fill("mygame");
    await page.getByRole("button", { name: "Add a binding" }).click();
    await page.getByLabel("Binding 1: when this happens").selectOption("gamepad.LeftStick");
    await page.getByLabel("Binding 1: output").selectOption("xbox");
    await expect(page.getByLabel("Binding 1: control")).toHaveValue("LeftStick");
    await page.getByRole("button", { name: "Save new layout" }).click();
    await expect(page.getByRole("status")).toContainText("Saved My test game");
    await expect(page.getByRole("combobox", { name: "Layout", exact: true })).toContainText("My test game");
  });

  test("profiles: create, rename, export and import", async ({ page }) => {
    await open(page);
    await page.getByRole("button", { name: "Profiles" }).click();
    await page.getByLabel("Name").nth(1).fill("Sam");
    await page.getByRole("button", { name: "Create" }).click();
    await expect(page.getByLabel("Player")).toHaveValue("sam");
    const download = page.waitForEvent("download");
    await page.getByRole("button", { name: "Export Sam…" }).click();
    const file = await (await download).path();
    await page.getByLabel("Import a profile file").setInputFiles(file!);
    await expect(page.getByRole("status")).toContainText("Imported Sam (imported)");
    await page.getByLabel("Import a profile file").setInputFiles({ name: "bad.json", mimeType: "application/json", buffer: Buffer.from("{ nope") });
    await expect(page.getByRole("status")).toContainText("isn't an Overjoyed profile");
  });

  test("settings survive a reload", async ({ page }) => {
    await open(page);
    await page.getByRole("button", { name: "Settings" }).click();
    await page.getByLabel("Dwell time").selectOption("500");
    await page.getByRole("radio", { name: "Light" }).check();
    await page.reload();
    await expect(page.locator("html")).toHaveAttribute("data-theme", "light");
    await page.getByRole("button", { name: "Settings" }).click();
    await expect(page.getByLabel("Dwell time")).toHaveValue("500");
  });
});

test("leaving Home while a dial slice is held releases it", async ({ page }) => {
  await open(page);
  await page.keyboard.press("Alt+s");
  await page.getByRole("group", { name: "Dial" }).focus();
  await page.keyboard.down("ArrowRight");
  await expect(page.locator(".held")).toContainText("keyboard.D");
  await page.getByRole("button", { name: "Settings" }).click();
  await expect(page.locator(".held")).toHaveCount(0);
});
