import { useEffect, useState } from 'react';
import { Star } from 'lucide-react';
import { Link, useLocation } from 'react-router-dom';
import { useMyProductReview, useProductReviews, useSaveProductReview } from '../api/hooks';
import { useAuth } from './AuthContext';
import { Rating } from './ui/Rating';
import { Button } from './ui/Button';
import { ErrorMessage, InlineSkeleton } from './ui/Feedback';
import { useToast } from './ui/ToastContext';
import { uk } from '../i18n/uk';

export function ProductReviewsSection({ productId }: { productId: string }) {
  const auth = useAuth();
  const location = useLocation();
  const reviews = useProductReviews(productId);
  const mine = useMyProductReview(productId, Boolean(auth.profile));
  const saveReview = useSaveProductReview(productId);
  const toast = useToast();
  const [rating, setRating] = useState(5);
  const [comment, setComment] = useState('');

  useEffect(() => {
    if (location.hash === '#reviews') document.getElementById('reviews')?.scrollIntoView({ behavior: 'smooth', block: 'start' });
  }, [location.hash]);
  useEffect(() => {
    if (mine.data?.review) {
      setRating(mine.data.review.rating);
      setComment(mine.data.review.comment);
    }
  }, [mine.data?.review]);

  const submit = async (event: React.FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    try {
      await saveReview.mutateAsync({ rating, comment: comment.trim() });
      toast(uk.product.reviewSaved, 'success');
    } catch (error) {
      toast(error instanceof Error ? error.message : uk.product.reviewSaveFailed, 'danger');
    }
  };

  return <section id="reviews" className="surface-card mt-8 scroll-mt-24 p-5 md:p-8" aria-labelledby="product-reviews-title">
    <div className="flex flex-wrap items-end justify-between gap-3">
      <div>
        <h2 id="product-reviews-title" className="text-xl font-bold">{uk.product.reviewsTitle}</h2>
        {reviews.isSuccess && <div className="mt-2 flex flex-wrap items-center gap-3">
          <Rating value={reviews.data.averageRating} label={uk.product.ratingLabel} />
          <span className="font-semibold">{reviews.data.averageRating.toFixed(1)}</span>
          <span className="text-sm text-muted">{uk.product.reviewCount(reviews.data.reviewCount)}</span>
        </div>}
      </div>
    </div>

    <div className="mt-6 grid gap-8 lg:grid-cols-[minmax(0,1fr)_minmax(18rem,0.8fr)]">
      <div className="min-w-0">
        <h3 className="mb-4 font-bold">{uk.product.customerReviews}</h3>
        {reviews.isPending ? <InlineSkeleton />
          : reviews.isError ? <ErrorMessage message={uk.product.reviewsLoadFailed} onRetry={() => void reviews.refetch()} />
            : reviews.data.reviews.length === 0 ? <p className="text-sm text-muted">{uk.product.noReviews}</p>
              : <ul className="divide-y divide-border-soft">{reviews.data.reviews.map((review) => <li key={review.id} className="py-5 first:pt-0 last:pb-0">
                <div className="flex flex-wrap items-center gap-3">
                  <span className="font-semibold">{review.customerName}</span>
                  <Rating value={review.rating} label={uk.product.ratingLabel} />
                  {review.verifiedPurchase && <span className="rounded-full bg-success-soft px-2.5 py-1 text-xs font-semibold text-success">{uk.product.verifiedPurchase}</span>}
                  <time className="text-xs text-muted" dateTime={review.createdAt}>{formatReviewDate(review.createdAt)}</time>
                </div>
                <p className="mt-3 whitespace-pre-line break-words text-sm leading-6 text-muted">{review.comment}</p>
                {review.storeReply && <div className="mt-3 rounded-control border border-border-soft bg-page p-3"><p className="text-xs font-bold text-brand-strong">{uk.admin.merchantReply}</p><p className="mt-1 whitespace-pre-wrap text-sm">{review.storeReply}</p></div>}
                {review.updatedAt !== review.createdAt && <p className="mt-2 text-xs text-muted">{uk.product.reviewEdited}</p>}
              </li>)}</ul>}
      </div>

      <div className="min-w-0 rounded-control border border-border-soft bg-page p-4 md:p-5">
        <h3 className="font-bold">{mine.data?.hasReviewed ? uk.product.editReview : uk.product.writeReview}</h3>
        {!auth.profile ? <p className="mt-3 text-sm text-muted">{uk.product.signInToReview} <Link className="font-semibold text-brand-strong underline" to="/account/login">{uk.account.login}</Link></p>
          : mine.isPending ? <div className="mt-4"><InlineSkeleton /></div>
            : mine.isError ? <div className="mt-3"><ErrorMessage message={uk.product.reviewEligibilityFailed} onRetry={() => void mine.refetch()} /></div>
              : !mine.data.canReview && !mine.data.hasReviewed ? <p className="mt-3 text-sm text-muted">{uk.product.reviewOnlyAfterDelivery}</p>
                : <form className="mt-4 grid gap-4" onSubmit={(event) => void submit(event)}>
                  <fieldset>
                    <legend className="mb-2 text-sm font-medium">{uk.product.ratingQuestion}</legend>
                    <div className="flex items-center gap-1" role="radiogroup" aria-label={uk.product.ratingQuestion}>
                      {Array.from({ length: 5 }, (_, index) => {
                        const value = index + 1;
                        return <button key={value} type="button" role="radio" aria-checked={rating === value} aria-label={uk.product.starRating(value)} className="rounded-sm p-1 text-amber-500 focus-ring" onClick={() => setRating(value)}>
                          <Star size={25} fill={value <= rating ? 'currentColor' : 'none'} />
                        </button>;
                      })}
                    </div>
                  </fieldset>
                  <label className="grid gap-2 text-sm font-medium">{uk.product.reviewComment}
                    <textarea className="field min-h-28 resize-y" value={comment} maxLength={2000} onChange={(event) => setComment(event.target.value)} required minLength={3} />
                    <span className="text-xs font-normal text-muted">{uk.product.reviewCharacterCount(comment.length)}</span>
                  </label>
                  <Button type="submit" loading={saveReview.isPending} disabled={comment.trim().length < 3}>{uk.product.submitReview}</Button>
                </form>}
      </div>
    </div>
  </section>;
}

function formatReviewDate(value: string): string {
  return new Intl.DateTimeFormat('uk-UA', { dateStyle: 'medium' }).format(new Date(value));
}
