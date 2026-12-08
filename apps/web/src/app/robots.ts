import type { MetadataRoute } from "next";

const siteUrl = process.env.NEXT_PUBLIC_SITE_URL || "http://localhost:3000";

export default function robots(): MetadataRoute.Robots {
  return {
    rules: {
      userAgent: "*",
      allow: ["/", "/ar", "/en"],
      disallow: ["/ar/dashboard", "/en/dashboard", "/ar/tasks", "/en/tasks"],
    },
    sitemap: `${siteUrl}/sitemap.xml`,
  };
}
