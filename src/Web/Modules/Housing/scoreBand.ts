export type ScoreBand = "Overpriced" | "Dearer" | "Typical" | "Cheaper" | "GoodValue";

// The bands of the value-for-money score, each about a fifth of the market (the score is a percentile); the middle one is
// wider, as the model's error makes a few points around 50 noise.
export function findScoreBand(score: number): ScoreBand {
  if (score < 20) {
    return "Overpriced";
  }
  if (score < 40) {
    return "Dearer";
  }
  if (score <= 60) {
    return "Typical";
  }
  if (score <= 80) {
    return "Cheaper";
  }
  return "GoodValue";
}
