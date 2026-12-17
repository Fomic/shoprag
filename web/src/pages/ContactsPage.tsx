import { Clock3, Mail, MapPin, MessageCircle, Phone } from 'lucide-react';
import { Link } from 'react-router-dom';
import { storeContact } from '../content/store';

export function ContactsPage() {
  return <div className="space-y-8"><header className="max-w-2xl"><p className="section-eyebrow">Ми поруч</p><h1 className="section-title">Контакти</h1><p className="mt-4 text-lg leading-8 text-muted">Допоможемо обрати товар, уточнити деталі замовлення й розібратися з доставкою.</p></header>
    <div className="grid gap-6 lg:grid-cols-[1.2fr_1fr]"><section className="surface-card space-y-7 p-6 md:p-8" aria-label="Зв’язок із підтримкою">
      <h2 className="text-2xl font-bold">Команда підтримки</h2>
      <ContactItem icon={Phone} title="Телефонуйте"><a className="text-lg font-semibold text-brand-strong underline-offset-4 hover:underline" href={`tel:${storeContact.phoneHref}`}>{storeContact.phone}</a><p className="mt-1 text-sm text-muted">Підкажемо щодо вибору та оформлення</p></ContactItem>
      <ContactItem icon={Mail} title="Пишіть нам"><a className="break-all font-semibold text-brand-strong underline-offset-4 hover:underline" href={`mailto:${storeContact.email}`}>{storeContact.email}</a><p className="mt-1 text-sm text-muted">Для питань про покупку вкажіть номер замовлення</p></ContactItem>
      <ContactItem icon={Clock3} title="Графік роботи"><p>{storeContact.hours}</p><p className="mt-1 text-sm text-muted">Неділя — вихідний. Замовлення на сайті приймаємо цілодобово.</p></ContactItem>
      <ContactItem icon={MapPin} title="Офіс Крамниці"><p>{storeContact.address}</p><p className="mt-1 text-sm text-muted">Для кореспонденції. Видача замовлень здійснюється через Нову пошту.</p></ContactItem>
    </section><div className="space-y-6"><section className="surface-card bg-page p-6 md:p-8"><MessageCircle size={30} className="text-brand" aria-hidden="true" /><h2 className="mt-4 text-xl font-bold">Відповідь можна знайти швидше</h2><p className="mt-3 text-sm leading-7 text-muted">Щоб порівняти моделі, відкрийте порівняння й запитайте асистента. Інформацію про відправлення шукайте на сторінці замовлення з листа підтвердження.</p><div className="mt-5 grid gap-3"><Link className="button-secondary" to="/comparison">Порівняти товари</Link><Link className="button-secondary" to="/account">Мої замовлення</Link></div></section>
      <section className="surface-card p-6"><h2 className="font-bold">Корисні посилання</h2><ul className="mt-4 grid gap-3 text-sm font-medium text-brand-strong"><li><Link className="underline" to="/delivery-payment">Доставка й оплата</Link></li><li><Link className="underline" to="/returns-policy">Обмін і повернення</Link></li><li><Link className="underline" to="/blog">Поради покупцям</Link></li></ul></section></div></div>
    <p className="text-xs text-subtle">Демонстраційні контакти навчального магазину. Перед комерційним запуском їх буде замінено на реквізити продавця.</p>
  </div>;
}

function ContactItem({ icon: Icon, title, children }: { icon: typeof Mail; title: string; children: React.ReactNode }) {
  return <div className="flex items-start gap-4"><span className="rounded-control bg-page p-3 text-brand"><Icon size={21} aria-hidden="true" /></span><div className="min-w-0"><h3 className="mb-1 text-sm font-medium text-muted">{title}</h3>{children}</div></div>;
}
