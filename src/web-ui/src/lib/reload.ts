/** Reloads the whole page. A named function, so tests can replace it. */
export const reloadPage = (): void => {
  window.location.reload();
};

/** Opens an address of this app with a full page load. A named function, so tests can replace it. */
export const openAppPath = (path: string): void => {
  window.location.assign(path);
};
