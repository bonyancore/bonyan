import { describe, expect, it } from "vitest";
import {
  findRouteNodeById,
  getBreadcrumbsChain,
  matchRouteNode,
  routeRegistry,
} from "./navigation";

describe("routeRegistry", () => {
  it("resolves static and dynamic paths", () => {
    expect(matchRouteNode("/procurement")?.id).toBe("procurement");
    expect(matchRouteNode("/procurement/purchase-orders/abc-123")?.id).toBe(
      "procurement-order-detail",
    );
    expect(matchRouteNode("/contracts/c-1/variations")?.id).toBe(
      "contract-variations",
    );
  });

  it("builds complete breadcrumb chains for every node with a parent", () => {
    const withParent = routeRegistry.filter((node) => node.parent);
    expect(withParent.length).toBeGreaterThan(0);

    for (const node of withParent) {
      expect(findRouteNodeById(node.parent!)).toBeDefined();
      const chain = getBreadcrumbsChain(node);
      expect(chain.length).toBeGreaterThanOrEqual(2);
      expect(chain[chain.length - 1].id).toBe(node.id);
    }
  });
});
