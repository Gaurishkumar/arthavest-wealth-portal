import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { AlertTriangle, CheckCircle2 } from 'lucide-react';
import { useForm } from 'react-hook-form';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { api, ApiError } from '../../api/client';
import type { ApplicationDetail, Product } from '../../api/types';
import { Guilloche } from '../../components/Guilloche';
import { ProductNote } from '../../components/ProductNote';
import { Button, ErrorState, Field, FormError, Loading, PageHeader } from '../../components/ui';
import { categoryLabel, documentLabel, money, shortMoney, tenureText } from '../../lib/format';

export function Products() {
  const products = useQuery({ queryKey: ['products'], queryFn: ({ signal }) => api.get<Product[]>('/products', signal) });
  return (
    <>
      <PageHeader title="Products" lead="Rates are indicative. Choose one to see whether you are eligible and to apply." />
      {products.isPending && <Loading />}
      {products.isError && <ErrorState error={products.error} onRetry={() => products.refetch()} />}
      {products.data && <div className="notes">{products.data.map((p) => <ProductNote key={p.id} product={p} to={`/products/${p.id}`} />)}</div>}
    </>
  );
}

interface Form { amount: number; tenureMonths: number; purpose: string }

export function ProductPage() {
  const { id } = useParams();
  const product = useQuery({ queryKey: ['products', id], queryFn: ({ signal }) => api.get<Product>(`/products/${id}`, signal) });
  if (product.isPending) return <Loading />;
  if (product.isError) return <ErrorState error={product.error} onRetry={() => product.refetch()} />;
  const p = product.data;
  return (
    <>
      <PageHeader title={p.name} lead={p.tagline} />
      <div className="split">
        <div className="stack">
          <section className="certificate" data-category={p.category}>
            <Guilloche pattern={p.category} />
            <span className="note-category">{categoryLabel[p.category]}</span>
            <span className="note-rate">{p.indicativeRate.toFixed(2)}%<small>{p.rateLabel}</small></span>
            <p style={{ maxWidth: '46ch' }}>{p.description}</p>
          </section>
          <section className="sheet">
            <h2>What you need to know</h2>
            <dl className="facts">
              <div><dt>Amount</dt><dd>{shortMoney(p.minAmount)} to {shortMoney(p.maxAmount)}</dd></div>
              <div><dt>Term</dt><dd>{p.minTenureMonths === null ? 'No fixed term' : `${tenureText(p.minTenureMonths)} to ${tenureText(p.maxTenureMonths)}`}</dd></div>
              <div><dt>Age</dt><dd>{p.minAge} to {p.maxAge}</dd></div>
              <div><dt>Annual income</dt><dd>{p.minAnnualIncome === 0 ? 'No minimum' : `${shortMoney(p.minAnnualIncome)} or more`}</dd></div>
              <div><dt>Documents</dt><dd>{p.requiredDocuments.map((d) => documentLabel[d]).join(', ')}</dd></div>
            </dl>
          </section>
        </div>
        <ApplyPanel product={p} />
      </div>
    </>
  );
}

function ApplyPanel({ product: p }: { product: Product }) {
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { register, handleSubmit, setError, formState: { errors } } = useForm<Form>({
    defaultValues: { amount: p.minAmount, tenureMonths: p.minTenureMonths ?? undefined, purpose: '' },
  });
  const create = useMutation({
    mutationFn: (form: Form) => api.post<ApplicationDetail>('/applications', {
      productId: p.id,
      amount: form.amount,
      tenureMonths: p.minTenureMonths === null ? null : form.tenureMonths,
      purpose: form.purpose || null,
    }),
    onSuccess: (created) => {
      queryClient.invalidateQueries({ queryKey: ['applications'] });
      navigate(`/applications/${created.id}`);
    },
    onError: (e) => {
      if (e instanceof ApiError && e.code === 'amount_out_of_range') setError('amount', { message: e.message });
      if (e instanceof ApiError && e.code === 'tenure_out_of_range') setError('tenureMonths', { message: e.message });
    },
  });

  return (
    <section className="sheet stack" aria-labelledby="apply">
      <h2 id="apply" style={{ margin: 0 }}>Apply</h2>
      {p.isEligible === null && (
        <p className="notice notice-warn"><AlertTriangle size={18} aria-hidden="true" /><span>Complete your profile before applying. <Link to="/profile">Go to profile</Link></span></p>
      )}
      {p.isEligible === true && <p className="notice notice-good"><CheckCircle2 size={18} aria-hidden="true" />Your profile meets the basic conditions.</p>}
      {p.isEligible === false && (
        <div className="notice notice-warn"><AlertTriangle size={18} aria-hidden="true" /><div><strong>You do not meet every condition yet</strong>{p.eligibilityProblems.map((x) => <p key={x}>{x}</p>)}</div></div>
      )}
      <form className="stack" noValidate onSubmit={handleSubmit((form) => create.mutate(form))}>
        <FormError error={create.error} />
        <Field label="Amount in rupees" error={errors.amount?.message} hint={`${money(p.minAmount)} to ${money(p.maxAmount)}`}>
          {(f) => <input {...f} type="number" inputMode="numeric" step="1" {...register('amount', {
            valueAsNumber: true,
            validate: (v) => (v >= p.minAmount && v <= p.maxAmount) || `Enter between ${money(p.minAmount)} and ${money(p.maxAmount)}.`,
          })} />}
        </Field>
        {p.minTenureMonths !== null && (
          <Field label="Term in months" error={errors.tenureMonths?.message} hint={`${p.minTenureMonths} to ${p.maxTenureMonths} months`}>
            {(f) => <input {...f} type="number" inputMode="numeric" {...register('tenureMonths', {
              valueAsNumber: true,
              validate: (v) => (Number.isInteger(v) && v >= p.minTenureMonths! && v <= p.maxTenureMonths!) || `Enter between ${p.minTenureMonths} and ${p.maxTenureMonths} months.`,
            })} />}
          </Field>
        )}
        <Field label="Purpose (optional)" error={errors.purpose?.message}>
          {(f) => <textarea {...f} {...register('purpose', { maxLength: { value: 300, message: 'Use at most 300 characters.' } })} />}
        </Field>
        <Button type="submit" busy={create.isPending} disabled={p.isEligible !== true}>Start application</Button>
        <p className="small muted">This saves a draft. You submit it on the next page.</p>
      </form>
    </section>
  );
}
