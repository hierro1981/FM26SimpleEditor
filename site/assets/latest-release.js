(() => {
  const link = document.querySelector("[data-release-version]");
  if (!link) return;

  // Keep the link usable when GitHub is unavailable or rate-limits the request.
  fetch("https://api.github.com/repos/hierro1981/FM26SimpleEditor/releases/latest", {
    credentials: "omit",
    referrerPolicy: "no-referrer",
    headers: { Accept: "application/vnd.github+json" }
  })
    .then(response => response.ok ? response.json() : null)
    .then(release => {
      if (typeof release?.tag_name !== "string" || !release.tag_name.trim()) return;
      link.textContent += " · " + release.tag_name;
    })
    .catch(() => {});
})();
