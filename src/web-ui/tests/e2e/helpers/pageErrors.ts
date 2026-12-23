import { expect, type Page } from '@playwright/test';

/**
 * Feature 239: collect the page errors of a test. A page that crashes shows the error boundary, and the tabs around it
 * still work. Without this check, a tab test passes on a crashed page.
 */
export const watchPageErrors = (page: Page) => {
  const errors: string[] = [];
  page.on('pageerror', (error) => errors.push(error.message));
  return {
    expectNone: async () => {
      await expect(page.locator('.error-boundary')).toHaveCount(0);
      expect(errors).toEqual([]);
    },
  };
};
