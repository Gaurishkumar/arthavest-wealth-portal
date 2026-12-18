import { Link } from 'react-router-dom';
import type { Product } from '../api/types';
import { categoryLabel, shortMoney } from '../lib/format';
import { Guilloche } from './Guilloche';

/** A product drawn as a banknote of its own denomination. */
export function ProductNote({ product, to }: { product: Product; to: string }) {
  return (
    <Link to={to} className="note" data-category={product.category}>
      <Guilloche pattern={product.category} />
      <span className="note-category">{categoryLabel[product.category]}</span>
      <h3>{product.name}</h3>
      <p>{product.tagline}</p>
      <span className="note-foot">
        <span className="note-rate">{product.indicativeRate.toFixed(2)}%<small>{product.rateLabel}</small></span>
        <span className="small muted">from {shortMoney(product.minAmount)}</span>
      </span>
    </Link>
  );
}
