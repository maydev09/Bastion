import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { api } from "@shared/api/client";
import { toMarketQuery, type MarketView } from "./marketView";
import { offersQueryKey } from "./queryKeys";

// The offers of the filter compared across groups (GET /api/housing/market/groups).
export function useMarket(view: MarketView) {
  return useQuery({
    queryKey: [...offersQueryKey, "market", view],
    queryFn: async () => {
      const { data, error } = await api.GET("/api/housing/market/groups", {
        params: { query: toMarketQuery(view) },
      });
      if (error) {
        throw new Error((error as { code?: string }).code ?? "");
      }
      return data;
    },
    placeholderData: keepPreviousData,
  });
}
