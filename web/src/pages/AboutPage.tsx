import { ArrowRight, HeartHandshake, Scale, Sparkles, Truck } from 'lucide-react';
import { Link } from 'react-router-dom';

export function AboutPage() {
  return <div className="space-y-10 md:space-y-16">
    <section className="surface-card grid overflow-hidden lg:grid-cols-[1.2fr_1fr]"><div className="p-6 md:p-12"><p className="section-eyebrow">Знайомтеся, Крамниця</p><h1 className="mt-3 text-4xl font-extrabold leading-tight tracking-tight md:text-5xl">Хороші речі.<br /><span className="text-brand-strong">Зрозумілий вибір.</span></h1><p className="mt-6 max-w-xl text-lg leading-8 text-muted">Ми зібрали товари для щоденного життя в одному місці й подбали про те, щоб обирати їх було зручно: з чесними характеристиками, прозорою ціною та допомогою поруч.</p><Link className="button-primary mt-7" to="/catalog">Знайти своє в каталозі<ArrowRight size={18} /></Link></div>
      <div className="grid min-h-72 place-items-center bg-brand-soft p-8" aria-hidden="true"><div className="grid size-56 rotate-3 place-items-center rounded-[3rem] border border-brand/20 bg-surface shadow-panel"><span className="text-9xl font-extrabold text-brand-strong">К<span className="text-brand">.</span></span></div></div></section>
    <section className="mx-auto max-w-3xl text-center"><p className="section-eyebrow">Наша ідея</p><h2 className="mt-2 text-2xl font-bold md:text-3xl">Менше сумнівів перед покупкою</h2><p className="mt-5 leading-8 text-muted">Нам близький простий підхід: спочатку зрозуміти потребу, потім знайти відповідну річ. Тому в Крамниці можна відфільтрувати каталог, поставити моделі поруч у порівнянні й обговорити деталі з асистентом. Остаточний вибір завжди за вами.</p></section>
    <section className="grid gap-4 sm:grid-cols-2 lg:grid-cols-4">{[
      { icon: Scale, title: 'Характеристики поруч', text: 'Порівнюйте моделі одного типу та швидко знаходьте важливі відмінності.' },
      { icon: Sparkles, title: 'Консультація за каталогом', text: 'Асистент допоможе розібратися в описах і пояснить різницю між вибраними товарами.' },
      { icon: Truck, title: 'Зрозуміла доставка', text: 'Вибирайте пункт Нової пошти й переглядайте умови оплати перед підтвердженням.' },
      { icon: HeartHandshake, title: 'Підтримка після покупки', text: 'Історія замовлення, номер накладної та можливість подати заявку на повернення.' },
    ].map(({ icon: Icon, title, text }) => <article key={title} className="surface-card p-6"><Icon size={26} className="mb-5 text-brand" aria-hidden="true" /><h3 className="font-bold">{title}</h3><p className="mt-3 text-sm leading-7 text-muted">{text}</p></article>)}</section>
    <section className="surface-card flex flex-wrap items-center justify-between gap-6 p-6 md:p-9"><div><h2 className="text-2xl font-bold">Потрібна допомога з вибором?</h2><p className="mt-2 text-muted">Читайте поради в блозі або звертайтеся до команди Крамниці.</p></div><div className="flex flex-wrap gap-3"><Link className="button-secondary" to="/blog">До блогу</Link><Link className="button-primary" to="/contacts">Зв’язатися з нами</Link></div></section>
    <p className="text-xs text-subtle">Крамниця — навчальний проєкт інтернет-магазину. Історія бренду та контактні реквізити демонстраційні.</p>
  </div>;
}
