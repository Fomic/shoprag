import { uk } from '../i18n/uk';
import { PriceTag } from './ui/PriceTag';

export function PaymentBreakdown({ goodsTotal, deliveryCost, fee }: { goodsTotal: number; deliveryCost?: number | null; fee?: number | null }) {
  return <div className="space-y-3">
    <p className="font-semibold">{uk.checkout.cashOnDelivery}</p>
    <dl className="grid grid-cols-[1fr_auto] gap-x-3 gap-y-2 text-sm">
      <dt>{uk.checkout.goodsTotal}</dt><dd className="text-right"><PriceTag price={goodsTotal} /></dd>
      <dt>{uk.checkout.deliveryEstimate}</dt><dd className="text-right">{deliveryCost == null ? uk.checkout.carrierTariff : <PriceTag price={deliveryCost} />}</dd>
      {fee != null && <><dt>{uk.checkout.codFee}</dt><dd className="text-right"><PriceTag price={fee} /></dd></>}
      {deliveryCost != null && fee != null && <>
        <dt className="font-semibold">{uk.checkout.estimatedDue}</dt><dd className="text-right font-semibold"><PriceTag price={goodsTotal + deliveryCost + fee} /></dd>
      </>}
    </dl>
    <p className="text-sm text-muted">{uk.checkout.paymentTerms}</p>
    <a className="focus-ring rounded font-semibold text-brand-strong underline" href="https://novaposhta.ua/financial-services/money-transfer/to-sender/" target="_blank" rel="noreferrer">{uk.checkout.carrierPaymentTerms}</a>
  </div>;
}
