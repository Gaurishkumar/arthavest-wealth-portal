import { useQuery } from '@tanstack/react-query';
import { useEffect } from 'react';
import { Link } from 'react-router-dom';
import { api } from '../../api/client';
import type { Product } from '../../api/types';
import { Guilloche, Logo } from '../../components/Guilloche';
import { ProductNote } from '../../components/ProductNote';
import { Loading } from '../../components/ui';

export function Landing() {
  useEffect(() => { document.title = 'Arthavest'; }, []);
  const products = useQuery({ queryKey: ['products'], queryFn: ({ signal }) => api.get<Product[]>('/products', signal) });

  return (
    <div className="landing">
      <header className="landing-top">
        <Logo />
        <nav aria-label="Account">
          <Link to="/sign-in">Sign in</Link>
          <Link to="/register" className="btn btn-marigold">Open an account</Link>
        </nav>
      </header>
      <section className="hero">
        <Guilloche pattern="brand" className="hero-pattern" strokeWidth={0.28} />
        <div>
          <h1>Your money, with its papers in order.</h1>
          <p>Apply for savings, deposits, investments and loans in one place. Upload your documents once, and see exactly where each application stands.</p>
          <div className="hero-actions">
            <Link to="/register" className="btn btn-marigold">Open an account</Link>
            <a href="#products" className="btn btn-outline">See the products</a>
          </div>
        </div>
      </section>
      <section className="landing-products" id="products">
        <h2>Five products, one set of documents</h2>
        {products.isPending && <Loading />}
        {products.data && (
          <div className="notes">
            {products.data.map((p) => <ProductNote key={p.id} product={p} to="/register" />)}
          </div>
        )}
        {products.isError && <p>Products could not be loaded right now. You can still sign in.</p>}
      </section>
      <footer className="landing-foot">
        Arthavest is a fictional bank built for an internship assessment. Rates and products are illustrative.
      </footer>
    </div>
  );
}
