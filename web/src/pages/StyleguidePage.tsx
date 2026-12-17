import { useState } from 'react';
import { Heart, Search, ShoppingCart } from 'lucide-react';
import { uk } from '../i18n/uk';
import { Accordion, AccordionItem } from '../components/ui/Accordion';
import { Badge } from '../components/ui/Badge';
import { Breadcrumbs } from '../components/ui/Breadcrumbs';
import { Button } from '../components/ui/Button';
import { Card } from '../components/ui/Card';
import { Checkbox } from '../components/ui/Checkbox';
import { EmptyState } from '../components/ui/EmptyState';
import { ErrorState } from '../components/ui/ErrorState';
import { IconButton } from '../components/ui/IconButton';
import { Input } from '../components/ui/Input';
import { Modal, Drawer } from '../components/ui/Dialog';
import { Pagination } from '../components/ui/Pagination';
import { QuantityStepper } from '../components/ui/QuantityStepper';
import { RadioGroup } from '../components/ui/RadioGroup';
import { Rating } from '../components/ui/Rating';
import { RangeInput } from '../components/ui/RangeInput';
import { Select, SelectItem } from '../components/ui/Select';
import { Skeleton } from '../components/ui/Skeleton';
import { Spinner } from '../components/ui/Spinner';
import { Tabs, TabsContent, TabsList, TabsTrigger } from '../components/ui/Tabs';
import { Tooltip } from '../components/ui/Tooltip';
import { useToast } from '../components/ui/ToastContext';

function ComponentGallery({ theme }: { theme: 'light' | 'dark' }) {
  const [modalOpen, setModalOpen] = useState(false);
  const [drawerOpen, setDrawerOpen] = useState(false);
  const [checked, setChecked] = useState(true);
  const [radio, setRadio] = useState('standard');
  const [range, setRange] = useState(45);
  const [quantity, setQuantity] = useState(2);
  const [page, setPage] = useState(2);
  const [select, setSelect] = useState('one');
  const showToast = useToast();

  return <section data-theme={theme} className="min-w-0 rounded-panel border border-border-soft bg-page p-4 text-text sm:p-6">
    <h2 className="mb-6 text-xl font-bold">{theme === 'light' ? uk.styleguide.lightTheme : uk.styleguide.darkTheme}</h2>
    <div className="grid min-w-0 gap-8">
      <section className="grid gap-3"><h3 className="font-bold">{uk.styleguide.buttons}</h3><div className="flex flex-wrap items-center gap-3"><Button>{uk.styleguide.buttons}</Button><Button variant="secondary">{uk.styleguide.secondary}</Button><Button variant="ghost">{uk.styleguide.ghost}</Button><Button variant="danger">{uk.styleguide.danger}</Button><Button size="sm">{uk.styleguide.small}</Button><Button size="lg">{uk.styleguide.large}</Button><Button loading>{uk.styleguide.loadingButton}</Button><Button disabled>{uk.styleguide.disabledButton}</Button><IconButton label={uk.navigation.wishlist}><Heart size={18} /></IconButton></div></section>

      <section className="grid gap-3"><h3 className="font-bold">{uk.styleguide.fields}</h3><div className="grid gap-4 md:grid-cols-2"><Input label={uk.styleguide.searchLabel} placeholder={uk.navigation.searchPlaceholder} leading={<Search size={18} />} hint={uk.styleguide.fieldHint} /><Input label={uk.styleguide.invalidField} defaultValue={uk.styleguide.invalidValue} error={uk.styleguide.fieldError} /><Select label={uk.styleguide.selectLabel} value={select} onValueChange={setSelect} placeholder={uk.styleguide.selectPlaceholder}><SelectItem value="one">{uk.styleguide.optionOne}</SelectItem><SelectItem value="two">{uk.styleguide.optionTwo}</SelectItem></Select></div></section>

      <section className="grid gap-3"><h3 className="font-bold">{uk.styleguide.selection}</h3><div className="grid gap-4 md:grid-cols-3"><Checkbox label={uk.styleguide.updates} checked={checked} onChange={(event) => setChecked(event.target.checked)} /><RadioGroup name={`delivery-${theme}`} legend={uk.styleguide.shipping} value={radio} onChange={setRadio} options={[{ value: 'standard', label: uk.styleguide.standard, description: uk.styleguide.noExtraFee }, { value: 'express', label: uk.styleguide.express }]} /><RangeInput label={uk.styleguide.range} value={range} onChange={setRange} /></div><QuantityStepper value={quantity} onChange={setQuantity} /></section>

      <section className="grid gap-3"><h3 className="font-bold">{uk.styleguide.status}</h3><div className="flex flex-wrap items-center gap-2"><Badge>{uk.styleguide.badgeNew}</Badge><Badge variant="success">{uk.styleguide.inStock}</Badge><Badge variant="warning">{uk.styleguide.badgeSale}</Badge><Badge variant="danger">{uk.styleguide.errorBadge}</Badge><Badge variant="info">{uk.styleguide.infoBadge}</Badge><Rating value={4} label={uk.styleguide.rating} /></div><Card className="flex items-center gap-3 p-4"><ShoppingCart aria-hidden="true" /><span>{uk.styleguide.productCard}</span></Card></section>

      <section className="grid gap-3"><h3 className="font-bold">{uk.styleguide.feedback}</h3><div className="flex flex-wrap items-center gap-4"><Spinner size="sm" /><Spinner /><Skeleton className="h-8 w-40" /></div><div className="grid gap-3 md:grid-cols-2"><EmptyState title={uk.styleguide.emptyTitle} description={uk.styleguide.emptyDescription} /><ErrorState message={uk.styleguide.errorDescription} onRetry={() => showToast(uk.common.retry, 'info')} /></div></section>

      <section className="grid gap-3"><h3 className="font-bold">{uk.styleguide.overlays}</h3><div className="flex flex-wrap gap-3"><Button onClick={() => setModalOpen(true)}>{uk.styleguide.modal}</Button><Button variant="secondary" onClick={() => setDrawerOpen(true)}>{uk.styleguide.drawer}</Button><Button variant="ghost" onClick={() => showToast(uk.styleguide.toastMessage, 'success')}>{uk.styleguide.toast}</Button><Tooltip content={uk.styleguide.tooltip}><IconButton label={uk.styleguide.tooltip}><Search aria-hidden="true" size={18} /></IconButton></Tooltip></div><Modal open={modalOpen} onOpenChange={setModalOpen} title={uk.styleguide.dialogTitle} description={uk.styleguide.dialogDescription}><div className="flex justify-end"><Button onClick={() => setModalOpen(false)}>{uk.styleguide.close}</Button></div></Modal><Drawer open={drawerOpen} onOpenChange={setDrawerOpen} title={uk.styleguide.drawer}><p className="text-muted">{uk.styleguide.dialogDescription}</p></Drawer></section>

      <section className="grid gap-3"><h3 className="font-bold">{uk.styleguide.navigation}</h3><Tabs defaultValue="details" label={uk.styleguide.navigation}><TabsList><TabsTrigger value="details">{uk.styleguide.tabsFirst}</TabsTrigger><TabsTrigger value="delivery">{uk.footer.delivery}</TabsTrigger></TabsList><TabsContent value="details">{uk.styleguide.tabContent}</TabsContent><TabsContent value="delivery">{uk.footer.delivery}</TabsContent></Tabs><Breadcrumbs label={uk.styleguide.navigation} items={[{ label: uk.navigation.home, to: '/' }, { label: uk.navigation.catalog, to: '/catalog' }, { label: uk.styleguide.navigation }]} /><Pagination page={page} pageSize={10} totalCount={60} onPageChange={setPage} /></section>

      <section className="grid gap-3"><h3 className="font-bold">{uk.styleguide.disclosure}</h3><Accordion><AccordionItem value={`info-${theme}`} title={uk.styleguide.accordionTitle}>{uk.styleguide.accordionContent}</AccordionItem><AccordionItem value={`more-${theme}`} title={uk.styleguide.moreInfo}>{uk.footer.delivery}</AccordionItem></Accordion></section>
    </div>
  </section>;
}

export function StyleguidePage() {
  return <div className="grid min-w-0 gap-6">
    <header><p className="section-eyebrow">ShopRag</p><h1 className="section-title">{uk.styleguide.title}</h1><p className="mt-3 max-w-2xl text-muted">{uk.styleguide.description}</p></header>
    <div className="grid min-w-0 gap-6 xl:grid-cols-2"><ComponentGallery theme="light" /><ComponentGallery theme="dark" /></div>
  </div>;
}
