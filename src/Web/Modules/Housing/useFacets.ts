import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { api } from "@shared/api/client";
import { toFilterQuery, type OfferFilter } from "./offerView";
import { offersQueryKey } from "./queryKeys";

// How many offers each filter choice would show, and how many Bastion found since each of the moments
// (e.g. 24 hours ago, the last visit). facets is undefined until the first counts arrive; while new ones load,
// the previous stay and loading is true, so the page can dim them instead of showing them as current.
// enabled: false asks for nothing, e.g. for a closed dialog.
export function useFacets(filter: OfferFilter, countAddedSince: string[], enabled = true) {
  const query = useQuery({
    queryKey: [...offersQueryKey, "facets", filter, countAddedSince],
    queryFn: async () => {
      const { data, error } = await api.GET("/api/housing/offers/facets", {
        params: { query: { ...toFilterQuery(filter), countAddedSince } },
      });
      if (error) {
        throw new Error("facets");
      }
      return data;
    },
    placeholderData: keepPreviousData,
    // The counts change only with a collecting run (every few minutes), and they take seconds: the "more filters" window
    // and a remounted panel use the ones already counted for the same filter instead of counting again.
    staleTime: 60_000,
    enabled,
  });
  return { facets: query.data, loading: query.isFetching };
}
