import { AnimeDto, CellDto, RarityTier } from '../api/models';

/** Emoji per rarity tier, used on cells, in the result and in the share text. */
export const tierEmoji: Record<string, string> = {
  Common: '🟩',
  Uncommon: '🟨',
  Rare: '🟥',
  VeryRare: '💎',
};

export const emptyEmoji = '⬜';

export const tierLabel: Record<string, string> = {
  Common: 'Common',
  Uncommon: 'Uncommon',
  Rare: 'Rare',
  VeryRare: 'Very rare',
};

/** The cell's anime, if it has one. Kiota turns a JSON null object into an empty object, so check the ID. */
export function animeOf(cell: CellDto | null | undefined): AnimeDto | null {
  return cell?.anime?.id != null ? cell.anime : null;
}

export function emojiFor(tier: RarityTier | null | undefined): string {
  return (tier && tierEmoji[tier]) || emptyEmoji;
}
