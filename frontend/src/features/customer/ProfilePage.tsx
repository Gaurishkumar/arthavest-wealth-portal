import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useForm } from 'react-hook-form';
import { api, ApiError } from '../../api/client';
import type { EmploymentType, Profile, RiskAppetite } from '../../api/types';
import { useAuth, useUser } from '../../auth/AuthContext';
import { useToast } from '../../components/Toast';
import { Button, ErrorState, Field, FormError, Loading, PageHeader } from '../../components/ui';
import { humanize } from '../../lib/format';

interface Form {
  fullName: string; dateOfBirth: string; phoneNumber: string; taxId: string; addressLine: string; city: string;
  state: string; postalCode: string; employmentType: EmploymentType; annualIncome: number; riskAppetite: RiskAppetite;
}

const employment: EmploymentType[] = ['Salaried', 'SelfEmployed', 'BusinessOwner', 'Student', 'Retired', 'Unemployed'];
const risk: RiskAppetite[] = ['Conservative', 'Moderate', 'Aggressive'];
const codeToField: Record<string, keyof Form> = {
  age_invalid: 'dateOfBirth', tax_id_invalid: 'taxId', tax_id_in_use: 'taxId', tax_id_locked: 'taxId', phone_invalid: 'phoneNumber', postal_code_invalid: 'postalCode',
};

export function ProfilePage() {
  const query = useQuery({ queryKey: ['profile'], queryFn: ({ signal }) => api.get<Profile | null>('/profile', signal) });
  return (
    <>
      <PageHeader title="Profile" lead="We use this to check which products suit you. Your PAN is stored encrypted." />
      {query.isPending && <Loading />}
      {query.isError && <ErrorState error={query.error} onRetry={() => query.refetch()} />}
      {query.isSuccess && <ProfileForm profile={query.data} />}
    </>
  );
}

function ProfileForm({ profile }: { profile: Profile | null }) {
  const user = useUser();
  const { rename } = useAuth();
  const toast = useToast();
  const queryClient = useQueryClient();
  const { register, handleSubmit, setError, formState: { errors } } = useForm<Form>({
    defaultValues: profile
      ? { ...profile, taxId: '' }
      : { fullName: user.fullName, employmentType: 'Salaried', riskAppetite: 'Moderate' },
  });
  const save = useMutation({
    mutationFn: ({ fullName, dateOfBirth, phoneNumber, taxId, addressLine, city, state, postalCode, employmentType, annualIncome, riskAppetite }: Form) =>
      api.put<Profile>('/profile', { fullName, dateOfBirth, phoneNumber, taxId: profile ? null : taxId, addressLine, city, state, postalCode, employmentType, annualIncome, riskAppetite }),
    onSuccess: (saved) => {
      queryClient.setQueryData(['profile'], saved);
      rename(saved.fullName);
      queryClient.invalidateQueries({ queryKey: ['products'] }); // eligibility may have changed
      toast.success('Profile saved');
    },
    onError: (e) => {
      if (!(e instanceof ApiError)) return;
      for (const [name, message] of Object.entries(e.fieldErrors)) setError(name as keyof Form, { message });
      const field = codeToField[e.code];
      if (field) setError(field, { message: e.message });
    },
  });
  const required = (what: string) => ({ required: `Enter your ${what}.` });

  return (
    <form className="stack-lg" noValidate onSubmit={handleSubmit((f) => save.mutate(f))}>
      <FormError error={save.error} />
      <fieldset className="sheet">
        <legend>About you</legend>
        <div className="form-grid">
          <Field label="Full name, as on your PAN" error={errors.fullName?.message}>{(p) => <input {...p} autoComplete="name" {...register('fullName', required('full name'))} />}</Field>
          <Field label="Date of birth" error={errors.dateOfBirth?.message}>{(p) => <input {...p} type="date" autoComplete="bday" {...register('dateOfBirth', required('date of birth'))} />}</Field>
          <Field label="Mobile number" error={errors.phoneNumber?.message} hint="10 digits, without +91">
            {(p) => <input {...p} type="tel" inputMode="numeric" autoComplete="tel-national" {...register('phoneNumber', { required: 'Enter your mobile number.', pattern: { value: /^[6-9]\d{9}$/, message: 'Enter a 10-digit mobile number.' } })} />}
          </Field>
          {profile
            ? <Field label="PAN" hint="Contact support to change it.">{(p) => <input {...p} value={profile.maskedTaxId} readOnly className="mono" />}</Field>
            : <Field label="PAN" error={errors.taxId?.message} hint="For example ABCDE1234F. It cannot be changed later.">
                {(p) => <input {...p} className="mono" autoCapitalize="characters" autoComplete="off" maxLength={10} {...register('taxId', { required: 'Enter your PAN.', pattern: { value: /^[A-Za-z]{5}\d{4}[A-Za-z]$/, message: 'Enter a valid PAN, for example ABCDE1234F.' } })} />}
              </Field>}
        </div>
      </fieldset>
      <fieldset className="sheet">
        <legend>Address</legend>
        <div className="form-grid">
          <div className="span-all"><Field label="House, street and area" error={errors.addressLine?.message}>{(p) => <input {...p} autoComplete="street-address" {...register('addressLine', required('address'))} />}</Field></div>
          <Field label="City" error={errors.city?.message}>{(p) => <input {...p} autoComplete="address-level2" {...register('city', required('city'))} />}</Field>
          <Field label="State" error={errors.state?.message}>{(p) => <input {...p} autoComplete="address-level1" {...register('state', required('state'))} />}</Field>
          <Field label="PIN code" error={errors.postalCode?.message}>{(p) => <input {...p} inputMode="numeric" autoComplete="postal-code" maxLength={6} {...register('postalCode', { required: 'Enter your PIN code.', pattern: { value: /^[1-9]\d{5}$/, message: 'Enter a 6-digit PIN code.' } })} />}</Field>
        </div>
      </fieldset>
      <fieldset className="sheet">
        <legend>Work and investing</legend>
        <div className="form-grid">
          <Field label="Employment">{(p) => <select {...p} {...register('employmentType')}>{employment.map((e) => <option key={e} value={e}>{humanize(e)}</option>)}</select>}</Field>
          <Field label="Annual income in rupees" error={errors.annualIncome?.message}>
            {(p) => <input {...p} type="number" inputMode="numeric" {...register('annualIncome', { valueAsNumber: true, validate: (v) => (v >= 0 && v <= 1_000_000_000) || 'Enter your annual income, or 0.' })} />}
          </Field>
          <Field label="Risk appetite" hint="How you feel about investments going up and down.">{(p) => <select {...p} {...register('riskAppetite')}>{risk.map((r) => <option key={r}>{r}</option>)}</select>}</Field>
        </div>
      </fieldset>
      <div><Button type="submit" busy={save.isPending}>Save profile</Button></div>
    </form>
  );
}
