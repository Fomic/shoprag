import { Link } from 'react-router-dom';
import { uk } from '../i18n/uk';

export function NotFoundPage() {
  return <section className="surface-card mx-auto max-w-xl p-10 text-center"><h1 className="section-title">{uk.common.notFound}</h1><Link className="button-primary mt-6" to="/">{uk.checkout.backHome}</Link></section>;
}
