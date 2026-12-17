import { Link } from 'react-router-dom';
import { uk } from '../i18n/uk';

export function StoreTermsPage({ topic }: { topic: 'delivery' | 'returns' }) {
  const delivery = topic === 'delivery';
  return <article className="surface-card mx-auto max-w-2xl space-y-5 p-6 md:p-8">
    <h1 className="section-title">{delivery ? uk.footer.delivery : uk.footer.returns}</h1>
    {delivery ? <>
      <p>{uk.serviceTerms.delivery}</p>
      <p>{uk.checkout.paymentTerms}</p>
      <a className="font-semibold text-brand-strong underline" href="https://novaposhta.ua/financial-services/money-transfer/to-sender/" target="_blank" rel="noreferrer">{uk.checkout.carrierPaymentTerms}</a>
    </> : <>
      <p>{uk.serviceTerms.returns}</p>
      <p>{uk.serviceTerms.guestLink}</p>
      <Link className="font-semibold text-brand-strong underline" to="/account">{uk.account.orders}</Link>
    </>}
  </article>;
}
