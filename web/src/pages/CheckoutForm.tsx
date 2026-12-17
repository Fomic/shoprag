import { useCallback, useEffect, useMemo, useState } from 'react';
import { zodResolver } from '@hookform/resolvers/zod';
import { useForm, type SubmitHandler } from 'react-hook-form';
import { Building2, ChevronRight, MapPin, Search } from 'lucide-react';
import { z } from 'zod';
import { useNovaPoshtaCities, useNovaPoshtaLocations, useNovaPoshtaWarehouses } from '../api/hooks';
import type { NovaPoshtaCity, NovaPoshtaWarehouse, QuoteDestination } from '../api/client';
import { NovaPoshtaMap } from '../components/NovaPoshtaMap';
import { Modal } from '../components/ui/Dialog';
import { uk } from '../i18n/uk';

const checkoutSchema = z.object({
  fullName: z.string().trim().min(2, uk.validation.nameRequired),
  email: z.string().trim().email(uk.validation.emailInvalid),
  phone: z.string().trim().regex(/^\+?[0-9\s()-]{10,20}$/, uk.validation.phoneInvalid),
  cityRef: z.string().min(1, uk.validation.cityRequired),
  cityName: z.string().min(2, uk.validation.cityRequired),
  warehouseRef: z.string().min(1, uk.validation.warehouseRequired),
  warehouseName: z.string().min(2, uk.validation.warehouseRequired),
});

export type CheckoutValues = z.infer<typeof checkoutSchema>;

export function CheckoutForm({ onSubmit, onDestinationChange, submitting, disabled }: {
  onSubmit: SubmitHandler<CheckoutValues>;
  onDestinationChange?: (destination: QuoteDestination | null) => void;
  submitting: boolean;
  disabled?: boolean;
}) {
  const { register, handleSubmit, setValue, formState: { errors } } = useForm<CheckoutValues>({
    resolver: zodResolver(checkoutSchema),
    defaultValues: { fullName: '', email: '', phone: '', cityRef: '', cityName: '', warehouseRef: '', warehouseName: '' },
  });
  const [pickerOpen, setPickerOpen] = useState(false);
  const [cityQuery, setCityQuery] = useState('');
  const [warehouseQuery, setWarehouseQuery] = useState('');
  const [selectedCity, setSelectedCity] = useState<NovaPoshtaCity | null>(null);
  const [selectedWarehouse, setSelectedWarehouse] = useState<NovaPoshtaWarehouse | null>(null);
  const debouncedCityQuery = useDebouncedValue(cityQuery, 600);
  const debouncedWarehouseQuery = useDebouncedValue(warehouseQuery, 600);
  const locations = useNovaPoshtaLocations(pickerOpen);
  const cities = useNovaPoshtaCities(selectedCity ? '' : debouncedCityQuery);
  const warehouses = useNovaPoshtaWarehouses(selectedCity?.ref ?? '', debouncedWarehouseQuery, pickerOpen);
  const cityOptions = (cities.data ?? []).slice(0, 8);
  const warehouseOptions = useMemo(() => [...new Map((warehouses.data?.pages.flat() ?? [])
    .map((warehouse) => [warehouse.ref, warehouse])).values()], [warehouses.data]);
  const mapLocations = useMemo(() => {
    const directory = locations.data?.warehouses ?? [];
    if (!selectedCity) return directory;
    const cityRef = selectedCity.ref.toLowerCase();
    const points = new Map(directory.filter((point) => point.settlementRef?.toLowerCase() === cityRef).map((point) => [point.ref, point]));
    for (const warehouse of warehouseOptions) {
      if (points.has(warehouse.ref)) continue;
      points.set(warehouse.ref, { ...warehouse, settlementRef: selectedCity.ref, cityDescription: selectedCity.name });
    }
    return [...points.values()];
  }, [locations.data, selectedCity, warehouseOptions]);
  const citySearchSettled = cityQuery.trim() === debouncedCityQuery.trim();
  const warehouseSearchSettled = warehouseQuery.trim() === debouncedWarehouseQuery.trim();
  const destinationError = errors.cityRef?.message ?? errors.cityName?.message ?? errors.warehouseRef?.message ?? errors.warehouseName?.message;

  const selectCity = (city: NovaPoshtaCity) => {
    setSelectedCity(city);
    setCityQuery(city.fullName);
    setValue('cityRef', city.ref, { shouldValidate: true });
    setValue('cityName', city.fullName, { shouldValidate: true });
    setSelectedWarehouse(null);
    setWarehouseQuery('');
    setValue('warehouseRef', '', { shouldValidate: true });
    setValue('warehouseName', '', { shouldValidate: true });
    onDestinationChange?.(null);
  };

  const selectWarehouse = useCallback((warehouse: NovaPoshtaWarehouse) => {
    const cityRef = selectedCity?.ref || warehouse.settlementRef;
    const cityName = selectedCity?.name || warehouse.cityDescription;
    if (cityRef && cityName) {
      const city = { ref: cityRef, name: cityName, fullName: cityName };
      setSelectedCity(city);
      setCityQuery(cityName);
      setValue('cityRef', cityRef, { shouldValidate: true });
      setValue('cityName', cityName, { shouldValidate: true });
    }
    setSelectedWarehouse(warehouse);
    setValue('warehouseRef', warehouse.ref, { shouldValidate: true });
    setValue('warehouseName', warehouse.name, { shouldValidate: true });
    onDestinationChange?.(cityRef ? { cityRef, warehouseRef: warehouse.ref, warehouseNumber: warehouse.number } : null);
    setWarehouseQuery('');
    setPickerOpen(false);
  }, [onDestinationChange, selectedCity, setValue]);

  const changeCity = () => {
    setSelectedCity(null);
    setSelectedWarehouse(null);
    setCityQuery('');
    setWarehouseQuery('');
    setValue('cityRef', '', { shouldValidate: true });
    setValue('cityName', '', { shouldValidate: true });
    setValue('warehouseRef', '', { shouldValidate: true });
    setValue('warehouseName', '', { shouldValidate: true });
    onDestinationChange?.(null);
  };

  return <>
    <form className="space-y-5" noValidate onSubmit={handleSubmit(onSubmit)}>
      <FormField id="checkout-name" label={uk.checkout.name} error={errors.fullName?.message}><input id="checkout-name" className="field" autoComplete="name" aria-invalid={Boolean(errors.fullName)} aria-describedby={errors.fullName ? 'checkout-name-error' : undefined} {...register('fullName')} /></FormField>
      <FormField id="checkout-email" label={uk.checkout.email} error={errors.email?.message}><input id="checkout-email" className="field" type="email" autoComplete="email" aria-invalid={Boolean(errors.email)} aria-describedby={errors.email ? 'checkout-email-error' : undefined} {...register('email')} /></FormField>
      <FormField id="checkout-phone" label={uk.checkout.phone} error={errors.phone?.message}><input id="checkout-phone" className="field" type="tel" placeholder={uk.checkout.phonePlaceholder} autoComplete="tel" aria-invalid={Boolean(errors.phone)} aria-describedby={errors.phone ? 'checkout-phone-error' : undefined} {...register('phone')} /></FormField>

      <input type="hidden" {...register('cityRef')} />
      <input type="hidden" {...register('cityName')} />
      <input type="hidden" {...register('warehouseRef')} />
      <input type="hidden" {...register('warehouseName')} />

      <div className="space-y-2">
        <p className="form-label">{uk.checkout.deliveryPoint}</p>
        <button
          id="checkout-delivery-point"
          className={`field focus-ring flex min-h-14 items-center gap-3 text-left ${destinationError ? 'border-danger' : ''}`}
          type="button"
          aria-invalid={Boolean(destinationError)}
          aria-describedby={destinationError ? 'checkout-delivery-point-error' : 'checkout-delivery-point-hint'}
          onClick={() => setPickerOpen(true)}
        >
          <MapPin aria-hidden="true" className="shrink-0 text-brand" size={20} />
          <span className="min-w-0 flex-1">
            {selectedCity && selectedWarehouse ? <>
              <span className="block truncate font-semibold text-text">{selectedCity.name}</span>
              <span className="block truncate text-sm text-muted">{selectedWarehouse.name}</span>
            </> : <span className="text-muted">{uk.checkout.chooseDeliveryPoint}</span>}
          </span>
          {selectedWarehouse ? <span className="shrink-0 text-sm font-semibold text-brand">{uk.checkout.changeDeliveryPoint}</span> : <ChevronRight aria-hidden="true" className="shrink-0 text-muted" size={20} />}
        </button>
        {destinationError
          ? <p id="checkout-delivery-point-error" className="text-sm font-medium text-danger" role="alert">{destinationError}</p>
          : <p id="checkout-delivery-point-hint" className="text-xs text-muted">{uk.checkout.novaPoshtaHint}</p>}
      </div>

      <button className="button-primary w-full sm:w-auto" type="submit" disabled={submitting || disabled}>{submitting ? uk.checkout.submitting : uk.checkout.submit}</button>
    </form>

    <Modal open={pickerOpen} onOpenChange={setPickerOpen} title={uk.checkout.deliveryPickerTitle} description={uk.checkout.deliveryPickerDescription} size="wide">
      <div className="space-y-5">
        {!selectedCity ? <div className="space-y-2">
          <label className="form-label" htmlFor="checkout-city-search">{uk.checkout.city}</label>
          <div className="relative">
            <Search aria-hidden="true" className="pointer-events-none absolute left-3 top-1/2 -translate-y-1/2 text-muted" size={18} />
            <input id="checkout-city-search" className="field pl-10" autoComplete="address-level2" value={cityQuery} placeholder={uk.checkout.cityPlaceholder}
              aria-controls="checkout-city-options" aria-autocomplete="list"
              onChange={(event) => setCityQuery(event.target.value)} />
          </div>
          {cityQuery.trim().length < 2 && <p className="text-sm text-muted">{uk.checkout.chooseCityPrompt}</p>}
          {citySearchSettled && cities.isPending && debouncedCityQuery.trim().length >= 2 && <p className="text-sm text-muted" role="status">{uk.common.loading}</p>}
          {citySearchSettled && cities.isError && <p className="text-sm text-danger" role="alert">{uk.checkout.novaPoshtaLookupFailed}</p>}
          {citySearchSettled && cityOptions.length > 0 && <SuggestionList id="checkout-city-options" items={cityOptions} getKey={(city) => city.ref} getLabel={(city) => city.fullName} onSelect={selectCity} />}
          {citySearchSettled && !cities.isPending && !cities.isError && debouncedCityQuery.trim().length >= 2 && cityOptions.length === 0 && <p className="text-sm text-muted">{uk.checkout.noCities}</p>}
        </div> : <>
          <div className="flex flex-wrap items-center justify-between gap-3 rounded-control border border-border-soft bg-page p-3">
            <div className="flex min-w-0 items-center gap-3">
              <MapPin aria-hidden="true" className="shrink-0 text-brand" size={20} />
              <div className="min-w-0"><p className="text-xs text-muted">{uk.checkout.city}</p><p className="truncate font-semibold">{selectedCity.fullName}</p></div>
            </div>
            <button className="button-secondary shrink-0" type="button" onClick={changeCity}>{uk.checkout.changeCity}</button>
          </div>
        </>}

        {(locations.isPending || locations.data?.status === 'loading') && <p className="text-sm text-muted" role="status">{uk.checkout.mapLoading}</p>}
        {locations.data?.status === 'refreshing' && <p className="text-sm text-muted" role="status">{uk.checkout.mapRefreshing}</p>}
        {(locations.isError || locations.data?.status === 'error') && <p className="text-sm text-muted" role="status">{mapLocations.length > 0 ? uk.checkout.mapIncomplete : uk.checkout.mapUnavailableManual}</p>}
        <NovaPoshtaMap warehouses={mapLocations} selectedCityRef={selectedCity?.ref} onSelect={selectWarehouse} />

        {!selectedCity ? <p className="text-sm text-muted">{uk.checkout.mapOrSearchCity}</p> : <div className="space-y-2">
          <label className="form-label" htmlFor="checkout-warehouse-search">{uk.checkout.warehouse}</label>
          <div className="relative">
            <Search aria-hidden="true" className="pointer-events-none absolute left-3 top-1/2 -translate-y-1/2 text-muted" size={18} />
            <input id="checkout-warehouse-search" className="field pl-10" autoComplete="off" value={warehouseQuery} placeholder={uk.checkout.warehousePlaceholder}
              aria-controls="checkout-warehouse-options" aria-autocomplete="list"
              onChange={(event) => setWarehouseQuery(event.target.value)} />
          </div>
          {selectedWarehouse && <p className="text-sm text-muted">{uk.checkout.selectedDeliveryPoint}: <span className="font-semibold text-text">{selectedWarehouse.name}</span></p>}
          {warehouses.isPending && <p className="text-sm text-muted" role="status">{uk.common.loading}</p>}
          {warehouseSearchSettled && warehouses.isError && !warehouses.isFetchNextPageError && <p className="text-sm text-danger" role="alert">{uk.checkout.novaPoshtaLookupFailed}</p>}
          {warehouseSearchSettled && warehouses.data !== undefined && warehouseOptions.length > 0 && <div className="min-w-0 space-y-2">
            <h3 className="font-semibold">{uk.checkout.warehouse}</h3><WarehouseList items={warehouseOptions} onSelect={selectWarehouse} />
          </div>}
          {warehouseSearchSettled && warehouses.isFetchNextPageError && <p className="text-sm text-danger" role="alert">{uk.checkout.warehousePageFailed}</p>}
          {warehouseSearchSettled && warehouses.hasNextPage && <button type="button" className="button-secondary" disabled={warehouses.isFetching} onClick={() => void warehouses.fetchNextPage()}>{warehouses.isFetchingNextPage ? uk.common.loading : uk.checkout.warehouseLoadMore}</button>}
          {warehouseSearchSettled && warehouses.data !== undefined && !warehouses.isPending && !warehouses.isError && warehouseOptions.length === 0 && <p className="text-sm text-muted">{uk.checkout.noWarehouses}</p>}
        </div>}
      </div>
    </Modal>
  </>;
}

function SuggestionList<T>({ id, items, getKey, getLabel, onSelect }: {
  id: string; items: T[]; getKey: (item: T) => string; getLabel: (item: T) => string; onSelect: (item: T) => void;
}) {
  return <ul id={id} className="grid max-h-72 gap-1 overflow-y-auto rounded-control border border-border-soft bg-surface p-1 shadow-lg" role="listbox">
    {items.map((item) => <li key={getKey(item)} role="none"><button type="button" role="option" aria-selected="false" className="focus-ring min-h-11 w-full rounded-control px-3 py-2 text-left text-sm hover:bg-page" onClick={() => onSelect(item)}>{getLabel(item)}</button></li>)}
  </ul>;
}

function WarehouseList({ items, onSelect }: { items: NovaPoshtaWarehouse[]; onSelect: (warehouse: NovaPoshtaWarehouse) => void }) {
  return <ul id="checkout-warehouse-options" className="grid max-h-[min(45dvh,24rem)] gap-1 overflow-y-auto rounded-control border border-border-soft bg-surface p-1 shadow-lg" role="listbox">
    {items.map((warehouse) => <li key={warehouse.ref} role="none">
      <button type="button" role="option" aria-selected="false" className="focus-ring flex min-h-14 w-full items-center gap-3 rounded-control px-3 py-2 text-left hover:bg-page" onClick={() => onSelect(warehouse)}>
        <Building2 aria-hidden="true" className="shrink-0 text-brand" size={18} />
        <span className="min-w-0"><span className="block truncate text-sm font-semibold text-text">{warehouse.name}</span>{warehouse.shortAddress && <span className="block truncate text-xs text-muted">{warehouse.shortAddress}</span>}</span>
        <ChevronRight aria-hidden="true" className="ml-auto shrink-0 text-muted" size={18} />
      </button>
    </li>)}
  </ul>;
}

function useDebouncedValue(value: string, delay: number): string {
  const [debounced, setDebounced] = useState(value);
  useEffect(() => {
    const timer = window.setTimeout(() => setDebounced(value), delay);
    return () => window.clearTimeout(timer);
  }, [value, delay]);
  return debounced;
}

function FormField({ id, label, error, children }: { id: string; label: string; error?: string; children: React.ReactNode }) {
  return <div className="space-y-2"><label className="form-label" htmlFor={id}>{label}</label>{children}{error && <p id={`${id}-error`} className="text-sm font-medium text-danger" role="alert">{error}</p>}</div>;
}
