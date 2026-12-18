import { useEffect, type ReactNode } from 'react';
import { Link } from 'react-router-dom';
import { Guilloche, Logo } from '../../components/Guilloche';

export function AuthPage({ title, line, children }: { title: string; line: string; children: ReactNode }) {
  useEffect(() => { document.title = `${title} · Arthavest`; }, [title]);
  return (
    <div className="auth">
      <div className="auth-art">
        <Guilloche pattern="brand" strokeWidth={0.3} />
        <Link to="/"><Logo /></Link>
        <p>{line}</p>
      </div>
      <main className="auth-form"><div><h1>{title}</h1>{children}</div></main>
    </div>
  );
}
