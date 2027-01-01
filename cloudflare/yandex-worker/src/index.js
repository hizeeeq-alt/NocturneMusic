export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    const cors = {
      "Access-Control-Allow-Origin": "*",
      "Access-Control-Allow-Methods": "GET, OPTIONS",
      "Access-Control-Allow-Headers": "Content-Type",
      "Cache-Control": "no-store"
    };
    if (request.method === "OPTIONS") return new Response(null, { headers: cors });
    if (url.pathname !== "/search" || request.method !== "GET") return Response.json({ error: "Not found" }, { status: 404, headers: cors });
    const query = (url.searchParams.get("text") || "").trim();
    if (!query || query.length > 120) return Response.json({ error: "Provide a search text (1–120 characters)." }, { status: 400, headers: cors });
    if (!env.YANDEX_TOKEN) return Response.json({ error: "Server is not configured." }, { status: 503, headers: cors });
    try {
      const upstream = new URL("https://api.music.yandex.net/search");
      upstream.searchParams.set("text", query);
      upstream.searchParams.set("type", "track");
      upstream.searchParams.set("page", "0");
      const response = await fetch(upstream, { headers: { "Authorization": "OAuth " + env.YANDEX_TOKEN, "Accept": "application/json", "User-Agent": "NocturneMusic/1.0" } });
      if (!response.ok) return Response.json({ error: "Yandex Music request failed.", upstreamStatus: response.status }, { status: response.status === 401 || response.status === 403 ? 502 : response.status, headers: cors });
      const payload = await response.json();
      const raw = payload?.result?.tracks?.results || [];
      const tracks = raw.slice(0, 30).map(track => {
        const artists = Array.isArray(track.artists) ? track.artists.map(a => a.name).filter(Boolean) : [];
        const cover = track.coverUri ? "https://" + String(track.coverUri).replace(/^https?:\\/\\//, "").replace("%%", "400x400") : "";
        return { id: String(track.id ?? ""), title: String(track.title ?? ""), artist: artists.join(", "), coverUrl: cover, trackUrl: track.id ? "https://music.yandex.ru/track/" + encodeURIComponent(String(track.id)) : "" };
      }).filter(track => track.id && track.title);
      return Response.json({ tracks }, { headers: cors });
    } catch { return Response.json({ error: "Yandex Music is temporarily unavailable." }, { status: 502, headers: cors }); }
  }
};
